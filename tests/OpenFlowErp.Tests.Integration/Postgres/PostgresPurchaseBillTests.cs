using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Accounting;
using OpenFlowErp.Modules.Accounting.Application;
using OpenFlowErp.Modules.Accounting.Contracts;
using OpenFlowErp.Modules.Accounting.Domain;
using OpenFlowErp.Modules.Accounting.Persistence;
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

namespace OpenFlowErp.Tests.Integration.Postgres;

public sealed class PostgresPurchaseBillTests : IClassFixture<PostgresDatabaseFixture>, IAsyncLifetime
{
    private static readonly DateOnly OpenDate = new(2028, 3, 15);

    private readonly PostgresDatabaseFixture _database;
    private ServiceProvider? _services;
    private string _apAccountCode = string.Empty;
    private string _expenseAccountCode = string.Empty;
    private string _taxAccountCode = string.Empty;

    public PostgresPurchaseBillTests(PostgresDatabaseFixture database) => _database = database;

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
        services.AddModule<PurchasingModule>(configuration);
        _services = services.BuildServiceProvider();

        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ModuleDatabaseMigrator>().MigrateAsync();

        await scope.ServiceProvider.GetRequiredService<OrganizationCompanyService>().UpsertSettingsAsync(
            new UpsertCompanySettingsRequest("USD", 1, "UTC", "yyyy-MM-dd", true, true));

        var fiscal = scope.ServiceProvider.GetRequiredService<FiscalCalendarService>();
        var year = (await fiscal.GetFiscalYearsAsync()).FirstOrDefault(y => y.Name == "FY2028")
            ?? await fiscal.CreateFiscalYearAsync(new CreateFiscalYearRequest("FY2028", new DateOnly(2028, 1, 1)));
        _ = year;

        var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
        var accountingQuery = scope.ServiceProvider.GetRequiredService<IAccountingQueryService>();
        var apControl = await accountingQuery.GetControlAccountAsync("AccountsPayable");

        if (apControl is null)
        {
            var createdAp = await accounts.CreateAccountAsync(
                new CreateAccountRequest($"21{Unique()}", "Accounts Payable", null, "Liability", null, true, "AccountsPayable"),
                default);
            _apAccountCode = createdAp.Code;
        }
        else
        {
            _apAccountCode = apControl.Code;
        }

        var expense = await accounts.CreateAccountAsync(
            new CreateAccountRequest($"51{Unique()}", "Purchases Expense", null, "Expense", null, false, null),
            default);
        _expenseAccountCode = expense.Code;

        var tax = await accounts.CreateAccountAsync(
            new CreateAccountRequest($"12{Unique()}", "Input VAT", null, "Asset", null, false, null),
            default);
        _taxAccountCode = tax.Code;
    }

    public async Task DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task Migrations_Apply_AndModelHasNoPendingChanges()
    {
        await using var scope = _services!.CreateAsyncScope();
        var purchasing = scope.ServiceProvider.GetRequiredService<PurchasingDbContext>();

        Assert.False(purchasing.Database.HasPendingModelChanges());
        Assert.Empty(await purchasing.Database.GetPendingMigrationsAsync());
    }

    [PostgresFact]
    public async Task CreateBillFromOrder_SupportsPartialBilling_AndRejectsOverBilling()
    {
        var (productId, warehouseId) = await CreateProductAndWarehouseAsync("PBILL");
        var order = await CreateSubmittedOrderAsync(productId, orderedQty: 10m, unitPrice: 25m, taxRatePercent: 10m);
        var orderLineId = order.Lines.Single().Id;

        await using var scope = _services!.CreateAsyncScope();
        var bills = scope.ServiceProvider.GetRequiredService<PurchaseBillService>();
        var receipts = scope.ServiceProvider.GetRequiredService<GoodsReceiptService>();

        // Reject billing before any goods are received.
        var beforeReceive = await Assert.ThrowsAsync<PurchasingDomainException>(() =>
            bills.CreateBillFromOrderAsync(
                order.Id,
                new CreatePurchaseBillFromOrderRequest(
                    $"INV-PRE-{Unique()}",
                    OpenDate,
                    OpenDate.AddDays(30),
                    null,
                    _taxAccountCode,
                    null,
                    [new CreatePurchaseBillFromOrderLineInput(orderLineId, 2m, _expenseAccountCode)])));
        Assert.Equal(PurchasingErrorKind.Conflict, beforeReceive.Kind);

        // Receive 6 out of 10 units.
        var grn = await receipts.ReceiveAsync(
            order.Id,
            new ReceivePurchaseOrderRequest(
                warehouseId,
                null,
                OpenDate,
                null,
                null,
                [new ReceivePurchaseOrderLineRequest(orderLineId, 6m)],
                $"grn-{Unique()}"));

        // Partial bill for 4 units succeeds.
        var firstBill = await bills.CreateBillFromOrderAsync(
            order.Id,
            new CreatePurchaseBillFromOrderRequest(
                $"INV-P1-{Unique()}",
                OpenDate,
                OpenDate.AddDays(30),
                null,
                _taxAccountCode,
                "First partial bill",
                [new CreatePurchaseBillFromOrderLineInput(orderLineId, 4m, _expenseAccountCode, GoodsReceiptLineId: grn.Lines.Single().Id)],
                grn.Id));

        Assert.Equal(PurchaseBillStatus.Draft, firstBill.Status);
        Assert.Equal(100m, firstBill.Subtotal);
        Assert.Equal(10m, firstBill.TaxTotal);
        Assert.Equal(110m, firstBill.GrandTotal);
        Assert.Equal(110m, firstBill.OutstandingAmount);

        // Over-billing (requesting 3 when only 2 remain billable) is rejected.
        var overBill = await Assert.ThrowsAsync<PurchasingDomainException>(() =>
            bills.CreateBillFromOrderAsync(
                order.Id,
                new CreatePurchaseBillFromOrderRequest(
                    $"INV-OVER-{Unique()}",
                    OpenDate,
                    OpenDate.AddDays(30),
                    null,
                    _taxAccountCode,
                    null,
                    [new CreatePurchaseBillFromOrderLineInput(orderLineId, 3m, _expenseAccountCode)])));
        Assert.Equal(PurchasingErrorKind.Conflict, overBill.Kind);

        // Billing the remaining 2 units succeeds.
        var secondBill = await bills.CreateBillFromOrderAsync(
            order.Id,
            new CreatePurchaseBillFromOrderRequest(
                $"INV-P2-{Unique()}",
                OpenDate,
                OpenDate.AddDays(30),
                null,
                _taxAccountCode,
                "Second partial bill",
                [new CreatePurchaseBillFromOrderLineInput(orderLineId, 2m, _expenseAccountCode)]));
        Assert.Equal(55m, secondBill.GrandTotal);

        // Cancelling the second bill releases its 2 units back to billable.
        var cancelled = await bills.CancelBillAsync(secondBill.Id);
        Assert.Equal(PurchaseBillStatus.Cancelled, cancelled.Status);

        var reBilled = await bills.CreateBillFromOrderAsync(
            order.Id,
            new CreatePurchaseBillFromOrderRequest(
                $"INV-P2B-{Unique()}",
                OpenDate,
                OpenDate.AddDays(30),
                null,
                _taxAccountCode,
                null,
                [new CreatePurchaseBillFromOrderLineInput(orderLineId, 2m, _expenseAccountCode)]));
        Assert.Equal(PurchaseBillStatus.Draft, reBilled.Status);
    }

    [PostgresFact]
    public async Task CreateBill_RejectsDuplicateSupplierInvoiceNumber_ForSameSupplier()
    {
        var (productId, _) = await CreateProductAndWarehouseAsync("DUPINV");
        var supplierId = await CreateSupplierAsync("SUPDUP");
        var invoiceNo = $"SUP-INV-{Unique()}";

        await using var scope = _services!.CreateAsyncScope();
        var bills = scope.ServiceProvider.GetRequiredService<PurchaseBillService>();

        var first = await bills.CreateBillAsync(new CreatePurchaseBillRequest(
            supplierId,
            invoiceNo,
            OpenDate,
            OpenDate.AddDays(15),
            "USD",
            null,
            null,
            null,
            [new CreatePurchaseBillLineInput(productId, 2m, 50m, _expenseAccountCode)]));

        var duplicate = await Assert.ThrowsAsync<PurchasingDomainException>(() =>
            bills.CreateBillAsync(new CreatePurchaseBillRequest(
                supplierId,
                $"  {invoiceNo.ToLowerInvariant()}  ",
                OpenDate,
                OpenDate.AddDays(15),
                "USD",
                null,
                null,
                null,
                [new CreatePurchaseBillLineInput(productId, 1m, 50m, _expenseAccountCode)])));
        Assert.Equal(PurchasingErrorKind.Conflict, duplicate.Kind);

        // Cancelling the first bill allows reusing the supplier invoice number.
        await bills.CancelBillAsync(first.Id);
        var recreated = await bills.CreateBillAsync(new CreatePurchaseBillRequest(
            supplierId,
            invoiceNo,
            OpenDate,
            OpenDate.AddDays(15),
            "USD",
            null,
            null,
            null,
            [new CreatePurchaseBillLineInput(productId, 2m, 50m, _expenseAccountCode)]));
        Assert.Equal(first.SupplierInvoiceNumber, recreated.SupplierInvoiceNumber);
    }

    [PostgresFact]
    public async Task PostBill_UpdatesBillAndCreatesBalancedJournalAtomically()
    {
        var (productId, _) = await CreateProductAndWarehouseAsync("POST");
        var supplierId = await CreateSupplierAsync("SUPPOST");

        await using var scope = _services!.CreateAsyncScope();
        var bills = scope.ServiceProvider.GetRequiredService<PurchaseBillService>();
        var accountingDb = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();

        var created = await bills.CreateBillAsync(new CreatePurchaseBillRequest(
            supplierId,
            $"INV-POST-{Unique()}",
            OpenDate,
            OpenDate.AddDays(30),
            "USD",
            null,
            _taxAccountCode,
            "Posted bill test",
            [
                new CreatePurchaseBillLineInput(productId, 2m, 100m, _expenseAccountCode, DiscountAmount: 20m, TaxRatePercent: 10m),
                new CreatePurchaseBillLineInput(productId, 1m, 50m, _expenseAccountCode, DiscountAmount: 0m, TaxRatePercent: 10m)
            ]));

        // Line 1: 200 - 20 = 180, tax 18. Line 2: 50, tax 5. Subtotal = 230, Tax = 23, GrandTotal = 253.
        Assert.Equal(230m, created.Subtotal);
        Assert.Equal(20m, created.DiscountTotal);
        Assert.Equal(23m, created.TaxTotal);
        Assert.Equal(253m, created.GrandTotal);

        var submitted = await bills.SubmitBillAsync(created.Id);
        Assert.Equal(PurchaseBillStatus.Submitted, submitted.Status);

        var posted = await bills.PostBillAsync(created.Id, null, null);
        Assert.Equal(PurchaseBillStatus.Posted, posted.Status);
        Assert.Equal(_apAccountCode, posted.PayableAccountCode);
        Assert.NotNull(posted.PostedJournalId);
        Assert.False(string.IsNullOrWhiteSpace(posted.PostedJournalNumber));
        Assert.NotNull(posted.PostedAtUtc);

        var accountsByCode = await accountingDb.Accounts
            .AsNoTracking()
            .Where(a => a.Code == _expenseAccountCode || a.Code == _taxAccountCode || a.Code == _apAccountCode)
            .ToDictionaryAsync(a => a.Code, a => a.Id);

        var journal = await accountingDb.JournalEntries
            .AsNoTracking()
            .Include(j => j.Lines)
            .SingleAsync(j => j.Id == posted.PostedJournalId!.Value);

        Assert.Equal(JournalStatus.Posted, journal.Status);
        Assert.Equal(253m, journal.TotalDebit);
        Assert.Equal(253m, journal.TotalCredit);
        Assert.Equal(230m, journal.Lines.Single(l => l.AccountId == accountsByCode[_expenseAccountCode]).Debit);
        Assert.Equal(23m, journal.Lines.Single(l => l.AccountId == accountsByCode[_taxAccountCode]).Debit);
        Assert.Equal(253m, journal.Lines.Single(l => l.AccountId == accountsByCode[_apAccountCode]).Credit);

        // Duplicate posting is rejected.
        var duplicatePost = await Assert.ThrowsAsync<PurchasingDomainException>(() =>
            bills.PostBillAsync(created.Id, null, null));
        Assert.Equal(PurchasingErrorKind.Conflict, duplicatePost.Kind);
    }

    [PostgresFact]
    public async Task PostBill_RollsBackWhenJournalPostingFails()
    {
        var (productId, _) = await CreateProductAndWarehouseAsync("ROLLBACK");
        var supplierId = await CreateSupplierAsync("SUPRB");

        await using var scope = _services!.CreateAsyncScope();
        var bills = scope.ServiceProvider.GetRequiredService<PurchaseBillService>();
        var purchasingDb = scope.ServiceProvider.GetRequiredService<PurchasingDbContext>();
        var accountingDb = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();

        // Use a non-existent expense account code so AccountingPostingService fails during posting.
        var badExpenseCode = $"9999{Unique()}";
        var created = await bills.CreateBillAsync(new CreatePurchaseBillRequest(
            supplierId,
            $"INV-RB-{Unique()}",
            OpenDate,
            OpenDate.AddDays(30),
            "USD",
            _apAccountCode,
            null,
            null,
            [new CreatePurchaseBillLineInput(productId, 1m, 75m, badExpenseCode)]));

        await bills.SubmitBillAsync(created.Id);

        await Assert.ThrowsAsync<AccountingDomainException>(() =>
            bills.PostBillAsync(created.Id, null, null));

        purchasingDb.ChangeTracker.Clear();
        var reloaded = await purchasingDb.PurchaseBills.AsNoTracking().SingleAsync(b => b.Id == created.Id);
        Assert.Equal(PurchaseBillStatus.Submitted, reloaded.Status);
        Assert.Null(reloaded.PostedJournalId);
        Assert.Null(reloaded.PostedAtUtc);

        var anyJournal = await accountingDb.JournalEntries
            .AsNoTracking()
            .AnyAsync(j => j.SourceDocumentId == created.Id);
        Assert.False(anyJournal);
    }

    private async Task<(Guid ProductId, Guid WarehouseId)> CreateProductAndWarehouseAsync(string prefix)
    {
        var tag = Unique();
        await using var scope = _services!.CreateAsyncScope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogService>();
        var inventory = scope.ServiceProvider.GetRequiredService<InventoryCatalogService>();

        var category = await catalog.CreateCategoryAsync(new CreateCategoryRequest($"{prefix}Cat-{tag}", null, null), default);
        var unit = await catalog.CreateUnitAsync(new CreateUnitOfMeasureRequest("Each", $"U{tag[..5]}", 0), default);
        var product = await catalog.CreateProductAsync(new CreateProductRequest($"{prefix}-{tag}", $"{prefix} Item", null, category.Id, unit.Id), default);
        var warehouse = await inventory.CreateWarehouseAsync(new CreateWarehouseRequest($"WH-{tag}", $"{prefix} WH", null, null), default);

        return (product.Id, warehouse.Id);
    }

    private async Task<Guid> CreateSupplierAsync(string prefix)
    {
        var tag = Unique();
        await using var scope = _services!.CreateAsyncScope();
        var suppliers = scope.ServiceProvider.GetRequiredService<SupplierService>();
        var supplier = await suppliers.CreateSupplierAsync(new CreateSupplierRequest(
            $"{prefix}{tag}",
            $"{prefix} Supplier {tag}",
            null,
            null,
            null,
            null,
            null,
            30,
            "USD",
            null));
        return supplier.Id;
    }

    private async Task<PurchaseOrderDto> CreateSubmittedOrderAsync(
        Guid productId,
        decimal orderedQty,
        decimal unitPrice,
        decimal taxRatePercent)
    {
        var supplierId = await CreateSupplierAsync("SUPPO");
        await using var scope = _services!.CreateAsyncScope();
        var orders = scope.ServiceProvider.GetRequiredService<PurchaseOrderService>();

        var created = await orders.CreateOrderAsync(new CreatePurchaseOrderRequest(
            supplierId,
            OpenDate,
            OpenDate.AddDays(7),
            "USD",
            null,
            null,
            [new PurchaseOrderLineInput(productId, orderedQty, unitPrice, taxRatePercent)]));

        return await orders.SubmitOrderAsync(created.Id);
    }

    private static string Unique() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
}
