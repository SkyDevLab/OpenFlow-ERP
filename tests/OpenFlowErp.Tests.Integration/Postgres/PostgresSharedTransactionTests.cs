using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Catalog;
using OpenFlowErp.Modules.Catalog.Application;
using OpenFlowErp.Modules.Catalog.Persistence;
using OpenFlowErp.Modules.Inventory;
using OpenFlowErp.Modules.Inventory.Application;
using OpenFlowErp.Modules.Inventory.Persistence;
using OpenFlowErp.Modules.Organization;
using OpenFlowErp.Modules.Organization.Application;

namespace OpenFlowErp.Tests.Integration.Postgres;

public sealed class PostgresSharedTransactionTests : IClassFixture<PostgresDatabaseFixture>, IAsyncLifetime
{
    private readonly PostgresDatabaseFixture _fixture;
    private ServiceProvider? _services;

    public PostgresSharedTransactionTests(PostgresDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        if (string.IsNullOrEmpty(_fixture.ConnectionString))
        {
            return;
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "PostgreSQL",
                ["Database:ConnectionString"] = _fixture.ConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPermissionAuthorization();
        services.AddDatabaseInfrastructure(configuration);
        services.AddModule<OrganizationModule>(configuration);
        services.AddModule<CatalogModule>(configuration);
        services.AddModule<InventoryModule>(configuration);
        _services = services.BuildServiceProvider();

        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ModuleDatabaseMigrator>().MigrateAsync();

        await scope.ServiceProvider.GetRequiredService<OrganizationCompanyService>().UpsertSettingsAsync(
            new UpsertCompanySettingsRequest("USD", 1, "UTC", "yyyy-MM-dd", true, true));
    }

    public async Task DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task SharedTransaction_CommitsAcrossCatalogAndInventoryAtomically()
    {
        Guid productId = Guid.Empty;
        Guid warehouseId = Guid.Empty;

        await using (var scope = _services!.CreateAsyncScope())
        {
            var coordinator = scope.ServiceProvider.GetRequiredService<IModuleTransactionCoordinator>();
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogService>();
            var warehouseSvc = scope.ServiceProvider.GetRequiredService<InventoryCatalogService>();
            var stockSvc = scope.ServiceProvider.GetRequiredService<InventoryStockService>();

            await coordinator.ExecuteInTransactionAsync(async ct =>
            {
                var cat = await catalog.CreateCategoryAsync(new CreateCategoryRequest("SharedTxCat", null, null), ct);
                var unit = await catalog.CreateUnitAsync(new CreateUnitOfMeasureRequest("Each", "STX", 0), ct);
                var prod = await catalog.CreateProductAsync(new CreateProductRequest("STX-001", "Shared Item", null, cat.Id, unit.Id), ct);
                var wh = await warehouseSvc.CreateWarehouseAsync(new CreateWarehouseRequest("STX-WH", "Shared WH", null, null), ct);

                await stockSvc.RecordReceiptAsync(
                    Guid.NewGuid().ToString("N"),
                    new StockChangeRequest(prod.Id, wh.Id, null, 25m, "STX-REC", "Atomic commit", null, 2m),
                    ct);

                productId = prod.Id;
                warehouseId = wh.Id;
            });
        }

        await using var verifyScope = _services!.CreateAsyncScope();
        var verifyCat = verifyScope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var verifyInv = verifyScope.ServiceProvider.GetRequiredService<InventoryDbContext>();

        Assert.True(await verifyCat.Products.AnyAsync(p => p.Id == productId));
        var balance = await verifyInv.StockBalances.SingleAsync(b => b.ProductId == productId && b.WarehouseId == warehouseId);
        Assert.Equal(25m, balance.QuantityOnHand);
    }

    [PostgresFact]
    public async Task SharedTransaction_RollsBackCatalogAndInventoryOnFailure()
    {
        var sku = $"ROLLBACK-{Guid.NewGuid():N}"[..16];

        await using (var scope = _services!.CreateAsyncScope())
        {
            var coordinator = scope.ServiceProvider.GetRequiredService<IModuleTransactionCoordinator>();
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogService>();
            var warehouseSvc = scope.ServiceProvider.GetRequiredService<InventoryCatalogService>();

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                coordinator.ExecuteInTransactionAsync(async ct =>
                {
                    var cat = await catalog.CreateCategoryAsync(new CreateCategoryRequest("RollbackCat", null, null), ct);
                    var unit = await catalog.CreateUnitAsync(new CreateUnitOfMeasureRequest("Each", $"RB{Guid.NewGuid():N}"[..6], 0), ct);
                    await catalog.CreateProductAsync(new CreateProductRequest(sku, "Rollback Item", null, cat.Id, unit.Id), ct);
                    await warehouseSvc.CreateWarehouseAsync(new CreateWarehouseRequest($"RBW-{Guid.NewGuid():N}"[..10], "RB WH", null, null), ct);

                    throw new InvalidOperationException("Simulated downstream module failure.");
                }));
        }

        await using var verifyScope = _services!.CreateAsyncScope();
        var verifyCat = verifyScope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var verifyInv = verifyScope.ServiceProvider.GetRequiredService<InventoryDbContext>();

        Assert.False(await verifyCat.Products.AnyAsync(p => p.Sku == sku));
        Assert.False(await verifyInv.Warehouses.AnyAsync(w => w.Name == "RB WH"));
    }

    [PostgresFact]
    public async Task SharedTransaction_EnlistsContextsResolvedBeforeAndAfterBegin()
    {
        await using var scope = _services!.CreateAsyncScope();
        var catalogDb = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var coordinator = scope.ServiceProvider.GetRequiredService<IModuleTransactionCoordinator>();

        await using var tx = await coordinator.BeginTransactionAsync();
        var inventoryDb = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();

        Assert.NotNull(catalogDb.Database.CurrentTransaction);
        Assert.NotNull(inventoryDb.Database.CurrentTransaction);
        Assert.Same(
            catalogDb.Database.CurrentTransaction!.GetDbTransaction(),
            inventoryDb.Database.CurrentTransaction!.GetDbTransaction());

        await tx.RollbackAsync();
    }

    [PostgresFact]
    public async Task SharedTransaction_HandlesDisposedParticipatingContextSafely()
    {
        await using var scope = _services!.CreateAsyncScope();
        var coordinator = scope.ServiceProvider.GetRequiredService<IModuleTransactionCoordinator>();
        var catalogDb = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();

        await using var tx = await coordinator.BeginTransactionAsync();
        await catalogDb.DisposeAsync();

        // Rollback/ClearTransactionAsync must not throw ObjectDisposedException on disposed context.
        await tx.RollbackAsync();
        Assert.False(coordinator.HasActiveTransaction);
    }

    [PostgresFact]
    public async Task SharedTransaction_RollsBackEarlierContextSaveChangesOnCancellation()
    {
        var sku = $"CANCEL-{Guid.NewGuid():N}"[..16];
        using var cts = new CancellationTokenSource();

        await using (var scope = _services!.CreateAsyncScope())
        {
            var coordinator = scope.ServiceProvider.GetRequiredService<IModuleTransactionCoordinator>();
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogService>();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                coordinator.ExecuteInTransactionAsync(async ct =>
                {
                    var cat = await catalog.CreateCategoryAsync(new CreateCategoryRequest("CancelCat", null, null), ct);
                    var unit = await catalog.CreateUnitAsync(new CreateUnitOfMeasureRequest("Each", $"CN{Guid.NewGuid():N}"[..6], 0), ct);
                    await catalog.CreateProductAsync(new CreateProductRequest(sku, "Cancelled Item", null, cat.Id, unit.Id), ct);

                    cts.Cancel();
                    ct.ThrowIfCancellationRequested();
                }, cts.Token));
        }

        await using var verifyScope = _services!.CreateAsyncScope();
        var verifyCat = verifyScope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        Assert.False(await verifyCat.Products.AnyAsync(p => p.Sku == sku));
    }
}
