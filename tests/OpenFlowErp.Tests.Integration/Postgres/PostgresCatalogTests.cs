using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Catalog.Application;
using OpenFlowErp.Modules.Catalog.Domain;
using OpenFlowErp.Modules.Catalog.Persistence;
using OpenFlowErp.Modules.Inventory.Application;
using OpenFlowErp.Modules.Inventory.Domain;
using OpenFlowErp.Modules.Inventory.Persistence;

namespace OpenFlowErp.Tests.Integration.Postgres;

public sealed class PostgresCatalogTests : IClassFixture<PostgresDatabaseFixture>
{
    private readonly PostgresDatabaseFixture _fixture;

    public PostgresCatalogTests(PostgresDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    [PostgresFact]
    public async Task CatalogMigrations_And_InventoryContractIntegration_WorkEndToEnd()
    {
        await using (var catMigrate = CreateCatalogContext())
        {
            await catMigrate.Database.MigrateAsync();
        }

        await using (var invMigrate = CreateInventoryContext())
        {
            await invMigrate.Database.MigrateAsync();
        }

        await using var catContext = CreateCatalogContext();
        await using var invContext = CreateInventoryContext();

        var catalogService = new CatalogService(catContext, [new InventoryPrecisionGuard(invContext)]);
        var catalogQuery = new CatalogQueryService(catContext);
        var warehouseService = new InventoryCatalogService(invContext);
        var stockService = new InventoryStockService(invContext, catalogQuery, new SqliteTestOrganizationQueryService(), TimeProvider.System);

        var category = await catalogService.CreateCategoryAsync(
            new CreateCategoryRequest("Electronics", null, null),
            CancellationToken.None);
        var unit = await catalogService.CreateUnitAsync(
            new CreateUnitOfMeasureRequest("Piece", "PC", 0),
            CancellationToken.None);
        var product = await catalogService.CreateProductAsync(
            new CreateProductRequest("ELEC-001", "Sensor", null, category.Id, unit.Id),
            CancellationToken.None);

        var warehouse = await warehouseService.CreateWarehouseAsync(
            new CreateWarehouseRequest("WH-PG", "Postgres Warehouse", null, null),
            CancellationToken.None);

        var receipt = await stockService.RecordReceiptAsync(
            Guid.NewGuid().ToString("N"),
            new StockChangeRequest(product.Id, warehouse.Id, null, 15m, "PG-REC-1", "Initial", null, 10m),
            CancellationToken.None);
        Assert.Equal(15m, receipt.Result.BalanceOnHand);

        // Nonexistent catalog ProductId must be rejected cleanly by Inventory via Catalog.Contracts.
        var missingEx = await Assert.ThrowsAsync<InventoryDomainException>(() =>
            stockService.RecordReceiptAsync(
                Guid.NewGuid().ToString("N"),
                new StockChangeRequest(Guid.NewGuid(), warehouse.Id, null, 5m, "PG-MISS", "Missing", null, 10m),
                CancellationToken.None));
        Assert.Equal(InventoryErrorKind.NotFound, missingEx.Kind);
    }

    [PostgresFact]
    public async Task PrecisionReduction_And_ConcurrentStockReceipt_SerializeViaAdvisoryLock_AndPreserveInvariant()
    {
        await using (var catMigrate = CreateCatalogContext())
        {
            await catMigrate.Database.MigrateAsync();
        }

        await using (var invMigrate = CreateInventoryContext())
        {
            await invMigrate.Database.MigrateAsync();
        }

        Guid unitId;
        Guid productId;
        Guid warehouseId;

        await using (var catSetup = CreateCatalogContext())
        await using (var invSetup = CreateInventoryContext())
        {
            var catSvc = new CatalogService(catSetup, [new InventoryPrecisionGuard(invSetup)]);
            var whSvc = new InventoryCatalogService(invSetup);

            var category = await catSvc.CreateCategoryAsync(
                new CreateCategoryRequest($"ConcCat-{Guid.NewGuid():N}"[..16], null, null),
                CancellationToken.None);
            var unit = await catSvc.CreateUnitAsync(
                new CreateUnitOfMeasureRequest($"ConcUnit-{Guid.NewGuid():N}"[..14], $"C{Guid.NewGuid():N}"[..6], 2),
                CancellationToken.None);
            var product = await catSvc.CreateProductAsync(
                new CreateProductRequest($"CONC-{Guid.NewGuid():N}"[..14], "Concurrent Item", null, category.Id, unit.Id),
                CancellationToken.None);
            var warehouse = await whSvc.CreateWarehouseAsync(
                new CreateWarehouseRequest($"WHC-{Guid.NewGuid():N}"[..10], "Conc WH", null, null),
                CancellationToken.None);

            unitId = unit.Id;
            productId = product.Id;
            warehouseId = warehouse.Id;
        }

        var receiptTask = Task.Run(async () =>
        {
            await using var catCtx = CreateCatalogContext();
            await using var invCtx = CreateInventoryContext();
            var stockSvc = new InventoryStockService(invCtx, new CatalogQueryService(catCtx), new SqliteTestOrganizationQueryService(), TimeProvider.System);
            try
            {
                await stockSvc.RecordReceiptAsync(
                    Guid.NewGuid().ToString("N"),
                    new StockChangeRequest(productId, warehouseId, null, 1.25m, "CONC-DEC", "Decimal receipt", null, 10m),
                    CancellationToken.None);
                return true;
            }
            catch (InventoryDomainException)
            {
                return false;
            }
        });

        var precisionTask = Task.Run(async () =>
        {
            await using var catCtx = CreateCatalogContext();
            await using var invCtx = CreateInventoryContext();
            var catSvc = new CatalogService(catCtx, [new InventoryPrecisionGuard(invCtx)]);
            try
            {
                await catSvc.UpdateUnitAsync(
                    unitId,
                    new UpdateUnitOfMeasureRequest("ConcUnit", $"C{unitId:N}"[..7], 0),
                    CancellationToken.None);
                return true;
            }
            catch (CatalogDomainException)
            {
                return false;
            }
        });

        var outcomes = await Task.WhenAll(receiptTask, precisionTask);
        var receiptSucceeded = outcomes[0];
        var precisionReduced = outcomes[1];

        // Strictly mutually exclusive under advisory locking: both cannot succeed.
        Assert.False(receiptSucceeded && precisionReduced);

        await using var verifyCat = CreateCatalogContext();
        await using var verifyInv = CreateInventoryContext();
        var finalUnit = await verifyCat.UnitsOfMeasure.AsNoTracking().SingleAsync(u => u.Id == unitId);
        var finalBalance = await verifyInv.StockBalances.AsNoTracking()
            .Where(b => b.ProductId == productId)
            .Select(b => b.QuantityOnHand)
            .FirstOrDefaultAsync();

        var normalized = finalBalance / 1.0000000000000000000000000000m;
        Assert.True(normalized.Scale <= finalUnit.Precision);
    }

    private PostgresCatalogDbContext CreateCatalogContext()
    {
        var builder = new DbContextOptionsBuilder<PostgresCatalogDbContext>();
        ModuleDbContextOptions.Configure(
            builder,
            DatabaseProvider.PostgreSQL,
            _fixture.ConnectionString,
            CatalogDbContext.SchemaName);
        return new PostgresCatalogDbContext(builder.Options);
    }

    private PostgresInventoryDbContext CreateInventoryContext()
    {
        var builder = new DbContextOptionsBuilder<PostgresInventoryDbContext>();
        ModuleDbContextOptions.Configure(
            builder,
            DatabaseProvider.PostgreSQL,
            _fixture.ConnectionString,
            InventoryDbContext.SchemaName);
        return new PostgresInventoryDbContext(builder.Options);
    }
}
