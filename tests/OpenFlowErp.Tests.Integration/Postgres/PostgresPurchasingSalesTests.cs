using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Catalog;
using OpenFlowErp.Modules.Catalog.Application;
using OpenFlowErp.Modules.Inventory;
using OpenFlowErp.Modules.Inventory.Application;
using OpenFlowErp.Modules.Organization;
using OpenFlowErp.Modules.Organization.Application;
using OpenFlowErp.Modules.Purchasing;
using OpenFlowErp.Modules.Purchasing.Application;
using OpenFlowErp.Modules.Purchasing.Domain;
using OpenFlowErp.Modules.Purchasing.Persistence;
using OpenFlowErp.Modules.Sales;
using OpenFlowErp.Modules.Sales.Application;
using OpenFlowErp.Modules.Sales.Domain;
using OpenFlowErp.Modules.Sales.Persistence;

namespace OpenFlowErp.Tests.Integration.Postgres;

public sealed class PostgresPurchasingSalesTests : IClassFixture<PostgresDatabaseFixture>, IAsyncLifetime
{
    private static readonly DateOnly Today = new(2026, 12, 8);

    private readonly PostgresDatabaseFixture _database;
    private ServiceProvider? _services;

    public PostgresPurchasingSalesTests(PostgresDatabaseFixture database) => _database = database;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrEmpty(_database.ConnectionString))
        {
            return;
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "PostgreSQL",
                ["Database:ConnectionString"] = _database.ConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPermissionAuthorization();
        services.AddDatabaseInfrastructure(configuration);
        services.AddModule<OrganizationModule>(configuration);
        services.AddModule<CatalogModule>(configuration);
        services.AddModule<InventoryModule>(configuration);
        services.AddModule<PurchasingModule>(configuration);
        services.AddModule<SalesModule>(configuration);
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
    public async Task Migrations_ApplyForPurchasingAndSales_AndModelsAreConsistent()
    {
        await using var scope = _services!.CreateAsyncScope();
        var purchasing = scope.ServiceProvider.GetRequiredService<PurchasingDbContext>();
        var sales = scope.ServiceProvider.GetRequiredService<SalesDbContext>();

        Assert.False(purchasing.Database.HasPendingModelChanges());
        Assert.Empty(await purchasing.Database.GetPendingMigrationsAsync());
        Assert.False(sales.Database.HasPendingModelChanges());
        Assert.Empty(await sales.Database.GetPendingMigrationsAsync());
    }

    [PostgresFact]
    public async Task GoodsReceipt_UpdatesStockOnce_AndReplayWithSameKeyIsIdempotent()
    {
        var (productId, warehouseId) = await CreateProductAndWarehouseAsync("RCV");
        var po = await CreateSubmittedPurchaseOrderAsync(productId, quantity: 10m, unitPrice: 5m);
        var lineId = po.Lines.Single().Id;

        var request = new ReceivePurchaseOrderRequest(
            warehouseId, null, Today, null, null,
            [new ReceivePurchaseOrderLineRequest(lineId, 4m)],
            "receipt-key-1");

        var first = await ReceiveAsync(po.Id, request);
        var replay = await ReceiveAsync(po.Id, request);

        Assert.Equal(first.Id, replay.Id);
        Assert.Equal(4m, await GetOnHandAsync(productId));

        var order = await GetOrderAsync(po.Id);
        Assert.Equal(PurchaseOrderStatus.PartiallyReceived, order.Status);
        Assert.Equal(4m, order.Lines.Single().ReceivedQuantity);
        Assert.Single(order.Receipts);

        var second = await ReceiveAsync(po.Id, request with
        {
            IdempotencyKey = "receipt-key-2",
            Lines = [new ReceivePurchaseOrderLineRequest(lineId, 6m)]
        });

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(10m, await GetOnHandAsync(productId));
        Assert.Equal(PurchaseOrderStatus.Received, (await GetOrderAsync(po.Id)).Status);
    }

    [PostgresFact]
    public async Task GoodsReceipt_OverReceipt_RollsBackWithoutStockChange()
    {
        var (productId, warehouseId) = await CreateProductAndWarehouseAsync("OVR");
        var po = await CreateSubmittedPurchaseOrderAsync(productId, quantity: 3m, unitPrice: 2m);

        await Assert.ThrowsAsync<PurchasingDomainException>(() => ReceiveAsync(po.Id, new ReceivePurchaseOrderRequest(
            warehouseId, null, Today, null, null,
            [new ReceivePurchaseOrderLineRequest(po.Lines.Single().Id, 4m)],
            "over-key")));

        Assert.Equal(0m, await GetOnHandAsync(productId));
        Assert.Empty((await GetOrderAsync(po.Id)).Receipts);
    }

    [PostgresFact]
    public async Task SalesDelivery_IssuesStockOnce_AndReplayWithSameKeyIsIdempotent()
    {
        var (productId, warehouseId) = await CreateProductAndWarehouseAsync("DLV");
        await StockAsync(productId, warehouseId, 10m, 5m);
        var order = await CreateConfirmedSalesOrderAsync((productId, 4m));
        var lineId = order.Lines.Single().Id;

        var request = new RecordDeliveryRequest(
            warehouseId, null, null, null, "delivery-key-1",
            [new RecordDeliveryLineRequest(lineId, 4m)]);

        await DeliverAsync(order.Id, request);
        await DeliverAsync(order.Id, request);

        Assert.Equal(6m, await GetOnHandAsync(productId));

        await using var scope = _services!.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
        var saved = await db.SalesOrders
            .Include(o => o.Lines)
            .Include(o => o.Deliveries).ThenInclude(d => d.Lines)
            .SingleAsync(o => o.Id == order.Id);

        Assert.Equal(SalesOrderStatus.Delivered, saved.Status);
        Assert.Equal(4m, saved.Lines.Single().QuantityDelivered);
        var note = Assert.Single(saved.Deliveries);
        Assert.Equal(5m, note.Lines.Single().UnitCost);
        Assert.Equal(20m, note.Lines.Single().TotalCogs);
    }

    [PostgresFact]
    public async Task SalesDelivery_FailureOnSecondLine_RollsBackInventoryAndOrder()
    {
        var (productA, warehouseId) = await CreateProductAndWarehouseAsync("RBA");
        var (productB, _) = await CreateProductAndWarehouseAsync("RBB");
        await StockAsync(productA, warehouseId, 10m, 3m);
        await StockAsync(productB, warehouseId, 1m, 3m);
        var order = await CreateConfirmedSalesOrderAsync((productA, 3m), (productB, 5m));

        await Assert.ThrowsAnyAsync<Exception>(() => DeliverAsync(order.Id, new RecordDeliveryRequest(
            warehouseId, null, null, null, "rollback-key",
            order.Lines.Select(l => new RecordDeliveryLineRequest(l.Id, l.QuantityOrdered)).ToList())));

        Assert.Equal(10m, await GetOnHandAsync(productA));
        Assert.Equal(1m, await GetOnHandAsync(productB));

        await using var scope = _services!.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
        var saved = await db.SalesOrders
            .Include(o => o.Lines)
            .Include(o => o.Deliveries)
            .SingleAsync(o => o.Id == order.Id);

        Assert.Empty(saved.Deliveries);
        Assert.All(saved.Lines, l => Assert.Equal(0m, l.QuantityDelivered));
        Assert.Equal(SalesOrderStatus.Confirmed, saved.Status);
    }

    [PostgresFact]
    public async Task Quotation_ConvertsToSalesOrderOnce()
    {
        var (productId, _) = await CreateProductAndWarehouseAsync("QUO");
        Guid customerId;
        Guid quotationId;

        await using (var scope = _services!.CreateAsyncScope())
        {
            var customers = scope.ServiceProvider.GetRequiredService<CustomerService>();
            var quotations = scope.ServiceProvider.GetRequiredService<QuotationService>();
            var customer = await customers.CreateCustomerAsync(
                new CreateCustomerRequest($"C-{Guid.NewGuid():N}"[..12], "Quote Customer", null, null, null, null, null, 30, null));
            customerId = customer.Id;
            var quotation = await quotations.CreateQuotationAsync(new CreateQuotationRequest(
                customerId, Today, null, "USD", null,
                [new SalesDocumentLineRequest(productId, 2m, 9m, 10m, null)]));
            quotationId = quotation.Id;
            await quotations.SendQuotationAsync(quotationId);
        }

        SalesOrderDetailDto order;
        await using (var scope = _services!.CreateAsyncScope())
        {
            order = await scope.ServiceProvider.GetRequiredService<QuotationService>().ConvertToSalesOrderAsync(quotationId);
        }

        Assert.Equal(quotationId, order.SourceQuotationId);
        Assert.Equal(customerId, order.CustomerId);
        Assert.Equal(2m, order.Lines.Single().QuantityOrdered);

        await using (var scope = _services!.CreateAsyncScope())
        {
            await Assert.ThrowsAsync<SalesDomainException>(
                () => scope.ServiceProvider.GetRequiredService<QuotationService>().ConvertToSalesOrderAsync(quotationId));

            var db = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
            Assert.Equal(1, await db.SalesOrders.CountAsync(o => o.SourceQuotationId == quotationId));
        }
    }

    private async Task<(Guid ProductId, Guid WarehouseId)> CreateProductAndWarehouseAsync(string prefix)
    {
        await using var scope = _services!.CreateAsyncScope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogService>();
        var inventory = scope.ServiceProvider.GetRequiredService<InventoryCatalogService>();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var category = await catalog.CreateCategoryAsync(new CreateCategoryRequest($"{prefix}-Cat-{suffix}", null, null), CancellationToken.None);
        var unit = await catalog.CreateUnitAsync(new CreateUnitOfMeasureRequest("Each", $"e{suffix}"[..8], 2), CancellationToken.None);
        var product = await catalog.CreateProductAsync(
            new CreateProductRequest($"{prefix}-{suffix}", $"{prefix} Item", null, category.Id, unit.Id), CancellationToken.None);
        var warehouse = await inventory.CreateWarehouseAsync(
            new CreateWarehouseRequest($"{prefix}{suffix}"[..10], $"{prefix} WH", null, null), CancellationToken.None);

        return (product.Id, warehouse.Id);
    }

    private async Task StockAsync(Guid productId, Guid warehouseId, decimal quantity, decimal unitCost)
    {
        await using var scope = _services!.CreateAsyncScope();
        var ops = scope.ServiceProvider.GetRequiredService<OpenFlowErp.Modules.Inventory.Contracts.IInventoryStockOperationService>();
        await ops.RecordReceiptAsync(
            Guid.NewGuid().ToString("N"),
            new OpenFlowErp.Modules.Inventory.Contracts.InventoryReceiptCommand(
                productId, warehouseId, null, quantity, unitCost, "SEED", "Seed stock", null));
    }

    private async Task<PurchaseOrderDto> CreateSubmittedPurchaseOrderAsync(Guid productId, decimal quantity, decimal unitPrice)
    {
        await using var scope = _services!.CreateAsyncScope();
        var suppliers = scope.ServiceProvider.GetRequiredService<SupplierService>();
        var orders = scope.ServiceProvider.GetRequiredService<PurchaseOrderService>();

        var supplier = await suppliers.CreateSupplierAsync(new CreateSupplierRequest(
            $"S-{Guid.NewGuid():N}"[..12], "PG Supplier", null, null, null, null, null));
        var created = await orders.CreateOrderAsync(new CreatePurchaseOrderRequest(
            supplier.Id, Today, null, "USD", null, null,
            [new PurchaseOrderLineInput(productId, quantity, unitPrice)]));
        return await orders.SubmitOrderAsync(created.Id);
    }

    private async Task<SalesOrderDetailDto> CreateConfirmedSalesOrderAsync(params (Guid ProductId, decimal Quantity)[] lines)
    {
        await using var scope = _services!.CreateAsyncScope();
        var customers = scope.ServiceProvider.GetRequiredService<CustomerService>();
        var orders = scope.ServiceProvider.GetRequiredService<SalesOrderService>();

        var customer = await customers.CreateCustomerAsync(
            new CreateCustomerRequest($"C-{Guid.NewGuid():N}"[..12], "PG Customer", null, null, null, null, null, 30, null));
        var created = await orders.CreateSalesOrderAsync(new CreateSalesOrderRequest(
            customer.Id, Today, null, "USD", null,
            lines.Select(l => new SalesDocumentLineRequest(l.ProductId, l.Quantity, 10m, 0m, null)).ToList()));
        return await orders.ConfirmSalesOrderAsync(created.Id);
    }

    private async Task<GoodsReceiptDto> ReceiveAsync(Guid orderId, ReceivePurchaseOrderRequest request)
    {
        await using var scope = _services!.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GoodsReceiptService>().ReceiveAsync(orderId, request);
    }

    private async Task DeliverAsync(Guid orderId, RecordDeliveryRequest request)
    {
        await using var scope = _services!.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SalesOrderService>().RecordDeliveryAsync(orderId, request);
    }

    private async Task<PurchaseOrderDto> GetOrderAsync(Guid orderId)
    {
        await using var scope = _services!.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<PurchaseOrderService>().GetOrderByIdAsync(orderId))!;
    }

    private async Task<decimal> GetOnHandAsync(Guid productId)
    {
        await using var scope = _services!.CreateAsyncScope();
        var summary = await scope.ServiceProvider.GetRequiredService<InventoryStockService>()
            .GetProductStockAsync(productId, CancellationToken.None);
        return summary?.TotalQuantityOnHand ?? 0m;
    }
}
