using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Accounting;
using OpenFlowErp.Modules.Accounting.Application;
using OpenFlowErp.Modules.Accounting.Domain;
using OpenFlowErp.Modules.Accounting.Persistence;
using OpenFlowErp.Modules.Catalog;
using OpenFlowErp.Modules.Catalog.Application;
using OpenFlowErp.Modules.Inventory;
using OpenFlowErp.Modules.Inventory.Application;
using OpenFlowErp.Modules.Inventory.Contracts;
using OpenFlowErp.Modules.Organization;
using OpenFlowErp.Modules.Organization.Application;
using OpenFlowErp.Modules.Sales;
using OpenFlowErp.Modules.Sales.Application;
using OpenFlowErp.Modules.Sales.Domain;
using OpenFlowErp.Modules.Sales.Persistence;

namespace OpenFlowErp.Tests.Integration.Postgres;

public sealed class PostgresSalesInvoiceTests : IClassFixture<PostgresDatabaseFixture>, IAsyncLifetime
{
    private static readonly DateOnly OpenDate = new(2027, 3, 15);
    private static readonly DateOnly ClosedDate = new(2027, 2, 10);

    private readonly PostgresDatabaseFixture _database;
    private ServiceProvider? _services;

    public PostgresSalesInvoiceTests(PostgresDatabaseFixture database) => _database = database;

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
        services.AddModule<AccountingModule>(configuration);
        services.AddModule<SalesModule>(configuration);
        _services = services.BuildServiceProvider();

        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ModuleDatabaseMigrator>().MigrateAsync();

        await scope.ServiceProvider.GetRequiredService<OrganizationCompanyService>().UpsertSettingsAsync(
            new UpsertCompanySettingsRequest("USD", 1, "UTC", "yyyy-MM-dd", true, true));

        var fiscal = scope.ServiceProvider.GetRequiredService<FiscalCalendarService>();
        var year = (await fiscal.GetFiscalYearsAsync()).FirstOrDefault(y => y.Name == "FY2027")
            ?? await fiscal.CreateFiscalYearAsync(new CreateFiscalYearRequest("FY2027", new DateOnly(2027, 1, 1)));
        var february = year.Periods.Single(p => p.StartDate <= ClosedDate && ClosedDate <= p.EndDate);
        if (string.Equals(february.Status, "Open", StringComparison.OrdinalIgnoreCase))
        {
            await fiscal.HardClosePeriodAsync(february.Id);
        }
    }

    public async Task DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task Migrations_ApplyForSalesInvoices_AndModelHasNoPendingChanges()
    {
        await using var scope = _services!.CreateAsyncScope();
        var sales = scope.ServiceProvider.GetRequiredService<SalesDbContext>();

        Assert.False(sales.Database.HasPendingModelChanges());
        Assert.Empty(await sales.Database.GetPendingMigrationsAsync());
    }

    [PostgresFact]
    public async Task CreateInvoiceFromOrder_SupportsPartialInvoicingAgainstDeliveredQuantity_AndRejectsOverInvoicing()
    {
        var (productId, warehouseId) = await CreateProductAndWarehouseAsync("SINV");
        await StockAsync(productId, warehouseId, quantity: 10m, unitCost: 8m);
        var order = await CreateConfirmedSalesOrderAsync(productId, quantity: 10m, unitPrice: 25m, taxRatePercent: 10m);
        var orderLineId = order.Lines.Single().Id;

        await using (var scope = _services!.CreateAsyncScope())
        {
            var invoices = scope.ServiceProvider.GetRequiredService<SalesInvoiceService>();
            var beforeDeliveryEx = await Assert.ThrowsAsync<SalesDomainException>(() =>
                invoices.CreateInvoiceFromOrderAsync(
                    order.Id,
                    new CreateSalesInvoiceFromOrderRequest(
                        OpenDate, null, null, null, null, null,
                        [new CreateSalesInvoiceFromOrderLineRequest(orderLineId, 1m, 0m, "4000")])));
            Assert.Equal(SalesErrorKind.Conflict, beforeDeliveryEx.Kind);
        }

        await DeliverAsync(order.Id, warehouseId, orderLineId, quantity: 6m);

        SalesInvoiceDetailDto firstInvoice;
        await using (var scope = _services!.CreateAsyncScope())
        {
            var invoices = scope.ServiceProvider.GetRequiredService<SalesInvoiceService>();
            firstInvoice = await invoices.CreateInvoiceFromOrderAsync(
                order.Id,
                new CreateSalesInvoiceFromOrderRequest(
                    OpenDate, null, null, null, null, null,
                    [new CreateSalesInvoiceFromOrderLineRequest(orderLineId, 4m, 0m, "4000")]));
        }

        Assert.Equal(order.Id, firstInvoice.SalesOrderId);
        Assert.Equal(SalesInvoiceStatus.Draft.ToString(), firstInvoice.Status);
        Assert.Equal(100m, firstInvoice.Subtotal);
        Assert.Equal(10m, firstInvoice.TaxTotal);
        Assert.Equal(110m, firstInvoice.GrandTotal);
        Assert.Equal(110m, firstInvoice.OutstandingAmount);

        await using (var scope = _services!.CreateAsyncScope())
        {
            var invoices = scope.ServiceProvider.GetRequiredService<SalesInvoiceService>();

            var overEx = await Assert.ThrowsAsync<SalesDomainException>(() =>
                invoices.CreateInvoiceFromOrderAsync(
                    order.Id,
                    new CreateSalesInvoiceFromOrderRequest(
                        OpenDate, null, null, null, null, null,
                        [new CreateSalesInvoiceFromOrderLineRequest(orderLineId, 3m, 0m, "4000")])));
            Assert.Equal(SalesErrorKind.Conflict, overEx.Kind);

            var secondInvoice = await invoices.CreateInvoiceFromOrderAsync(
                order.Id,
                new CreateSalesInvoiceFromOrderRequest(
                    OpenDate, null, null, null, null, null,
                    [new CreateSalesInvoiceFromOrderLineRequest(orderLineId, null, 0m, "4000")]));

            Assert.Equal(2m, secondInvoice.Lines.Single().Quantity);
            Assert.Equal(50m, secondInvoice.Subtotal);
            Assert.Equal(5m, secondInvoice.TaxTotal);
            Assert.Equal(55m, secondInvoice.GrandTotal);

            var exhaustedEx = await Assert.ThrowsAsync<SalesDomainException>(() =>
                invoices.CreateInvoiceFromOrderAsync(
                    order.Id,
                    new CreateSalesInvoiceFromOrderRequest(
                        OpenDate, null, null, null, null, null,
                        [new CreateSalesInvoiceFromOrderLineRequest(orderLineId, 1m, 0m, "4000")])));
            Assert.Equal(SalesErrorKind.Conflict, exhaustedEx.Kind);
        }
    }

    [PostgresFact]
    public async Task PostInvoice_AtomicallyUpdatesInvoiceAndPostsBalancedJournal_AndPreventsDuplicatePosting()
    {
        var (arCode, revenueCode, taxCode) = await EnsureInvoiceAccountsAsync();
        var (productId, _) = await CreateProductAndWarehouseAsync("POST");
        var customerId = await CreateCustomerAsync("Post Customer");

        SalesInvoiceDetailDto created;
        await using (var scope = _services!.CreateAsyncScope())
        {
            var invoices = scope.ServiceProvider.GetRequiredService<SalesInvoiceService>();
            created = await invoices.CreateInvoiceAsync(new CreateSalesInvoiceRequest(
                customerId,
                null,
                OpenDate,
                OpenDate.AddDays(30),
                "USD",
                "REF-INV-1",
                "Direct AR invoice",
                ReceivableAccountCode: null,
                TaxAccountCode: taxCode,
                [new CreateSalesInvoiceLineRequest(productId, 2m, 50m, 10m, 10m, revenueCode)]));

            created = await invoices.SubmitInvoiceAsync(created.Id);
            Assert.Equal(SalesInvoiceStatus.Submitted.ToString(), created.Status);
        }

        SalesInvoiceDetailDto posted;
        await using (var scope = _services!.CreateAsyncScope())
        {
            var invoices = scope.ServiceProvider.GetRequiredService<SalesInvoiceService>();
            posted = await invoices.PostInvoiceAsync(created.Id, "post-key-1", null);
        }

        Assert.Equal(SalesInvoiceStatus.Posted.ToString(), posted.Status);
        Assert.Equal(arCode, posted.ReceivableAccountCode);
        Assert.NotNull(posted.PostedJournalId);
        Assert.NotNull(posted.PostedJournalNumber);
        Assert.NotNull(posted.PostedAtUtc);
        Assert.Equal(90m, posted.Subtotal);
        Assert.Equal(10m, posted.DiscountTotal);
        Assert.Equal(9m, posted.TaxTotal);
        Assert.Equal(99m, posted.GrandTotal);

        await using (var scope = _services!.CreateAsyncScope())
        {
            var accountingDb = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
            var journal = await accountingDb.JournalEntries
                .AsNoTracking()
                .Include(j => j.Lines)
                .SingleAsync(j => j.Id == posted.PostedJournalId!.Value);

            Assert.Equal(JournalStatus.Posted, journal.Status);
            Assert.Equal("sales", journal.SourceModule);
            Assert.Equal("SalesInvoice", journal.SourceDocumentType);
            Assert.Equal(posted.Id, journal.SourceDocumentId);
            Assert.Equal(99m, journal.Lines.Sum(l => l.Debit));
            Assert.Equal(99m, journal.Lines.Sum(l => l.Credit));
            Assert.Equal(3, journal.Lines.Count);

            var invoices = scope.ServiceProvider.GetRequiredService<SalesInvoiceService>();
            var dupEx = await Assert.ThrowsAsync<SalesDomainException>(() =>
                invoices.PostInvoiceAsync(posted.Id, "post-key-2", null));
            Assert.Equal(SalesErrorKind.Conflict, dupEx.Kind);
        }
    }

    [PostgresFact]
    public async Task PostInvoice_RollsBackInvoiceStatus_WhenJournalPostingFails()
    {
        var (_, revenueCode, taxCode) = await EnsureInvoiceAccountsAsync();
        var (productId, _) = await CreateProductAndWarehouseAsync("ROLL");
        var customerId = await CreateCustomerAsync("Rollback Customer");

        SalesInvoiceDetailDto created;
        await using (var scope = _services!.CreateAsyncScope())
        {
            var invoices = scope.ServiceProvider.GetRequiredService<SalesInvoiceService>();
            created = await invoices.CreateInvoiceAsync(new CreateSalesInvoiceRequest(
                customerId,
                null,
                ClosedDate,
                ClosedDate.AddDays(30),
                "USD",
                "REF-CLOSED",
                "Should fail on closed period",
                ReceivableAccountCode: null,
                TaxAccountCode: taxCode,
                [new CreateSalesInvoiceLineRequest(productId, 1m, 100m, 0m, 10m, revenueCode)]));
        }

        await using (var scope = _services!.CreateAsyncScope())
        {
            var invoices = scope.ServiceProvider.GetRequiredService<SalesInvoiceService>();
            await Assert.ThrowsAsync<AccountingDomainException>(() =>
                invoices.PostInvoiceAsync(created.Id, "fail-key-1", null));
        }

        await using (var verifyScope = _services!.CreateAsyncScope())
        {
            var salesDb = verifyScope.ServiceProvider.GetRequiredService<SalesDbContext>();
            var accountingDb = verifyScope.ServiceProvider.GetRequiredService<AccountingDbContext>();

            var saved = await salesDb.SalesInvoices.AsNoTracking().SingleAsync(i => i.Id == created.Id);
            Assert.Equal(SalesInvoiceStatus.Draft, saved.Status);
            Assert.Null(saved.PostedJournalId);
            Assert.Null(saved.PostedAtUtc);
            Assert.False(await accountingDb.JournalEntries.AnyAsync(j => j.SourceDocumentId == created.Id));
        }
    }

    private async Task<(string ArCode, string RevenueCode, string TaxCode)> EnsureInvoiceAccountsAsync()
    {
        await using var scope = _services!.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
        var accountingDb = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();

        var existingAr = await accountingDb.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.IsControlAccount && a.ControlAccountType == ControlAccountType.AccountsReceivable && a.IsActive);

        string arCode;
        if (existingAr is not null)
        {
            arCode = existingAr.Code;
        }
        else
        {
            var tag = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
            var ar = await accounts.CreateAccountAsync(
                new CreateAccountRequest($"12{tag}", "Accounts Receivable", null, "Asset", null, true, "AccountsReceivable"),
                CancellationToken.None);
            arCode = ar.Code;
        }

        var revTag = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var rev = await accounts.CreateAccountAsync(
            new CreateAccountRequest($"40{revTag}", "Sales Revenue", null, "Revenue", null, false, null),
            CancellationToken.None);
        var tax = await accounts.CreateAccountAsync(
            new CreateAccountRequest($"22{revTag}", "Sales Tax Payable", null, "Liability", null, false, null),
            CancellationToken.None);

        return (arCode, rev.Code, tax.Code);
    }

    private async Task<Guid> CreateCustomerAsync(string name)
    {
        await using var scope = _services!.CreateAsyncScope();
        var customers = scope.ServiceProvider.GetRequiredService<CustomerService>();
        var customer = await customers.CreateCustomerAsync(new CreateCustomerRequest(
            $"C-{Guid.NewGuid():N}"[..12], name, null, null, null, null, null, 30, null));
        return customer.Id;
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
        var ops = scope.ServiceProvider.GetRequiredService<IInventoryStockOperationService>();
        await ops.RecordReceiptAsync(
            Guid.NewGuid().ToString("N"),
            new InventoryReceiptCommand(
                productId, warehouseId, null, quantity, unitCost, "SEED", "Seed stock", null));
    }

    private async Task<SalesOrderDetailDto> CreateConfirmedSalesOrderAsync(
        Guid productId,
        decimal quantity,
        decimal unitPrice,
        decimal taxRatePercent)
    {
        var customerId = await CreateCustomerAsync("Invoice Order Customer");
        await using var scope = _services!.CreateAsyncScope();
        var orders = scope.ServiceProvider.GetRequiredService<SalesOrderService>();

        var created = await orders.CreateSalesOrderAsync(new CreateSalesOrderRequest(
            customerId,
            OpenDate,
            null,
            "USD",
            null,
            [new SalesDocumentLineRequest(productId, quantity, unitPrice, taxRatePercent, null)]));

        return await orders.ConfirmSalesOrderAsync(created.Id);
    }

    private async Task DeliverAsync(Guid orderId, Guid warehouseId, Guid orderLineId, decimal quantity)
    {
        await using var scope = _services!.CreateAsyncScope();
        var orders = scope.ServiceProvider.GetRequiredService<SalesOrderService>();
        await orders.RecordDeliveryAsync(
            orderId,
            new RecordDeliveryRequest(
                warehouseId,
                null,
                null,
                null,
                Guid.NewGuid().ToString("N"),
                [new RecordDeliveryLineRequest(orderLineId, quantity)]));
    }
}
