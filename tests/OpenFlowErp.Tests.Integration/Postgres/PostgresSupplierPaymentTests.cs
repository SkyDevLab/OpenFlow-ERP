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

public sealed class PostgresSupplierPaymentTests : IClassFixture<PostgresDatabaseFixture>, IAsyncLifetime
{
    private static readonly DateOnly OpenDate = new(2028, 3, 15);
    private static readonly DateOnly ClosedDate = new(2028, 2, 15);

    private readonly PostgresDatabaseFixture _database;
    private ServiceProvider? _services;
    private string _apAccountCode = string.Empty;
    private string _cashAccountCode = string.Empty;
    private string _expenseAccountCode = string.Empty;

    public PostgresSupplierPaymentTests(PostgresDatabaseFixture database) => _database = database;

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

        var february = year.Periods.FirstOrDefault(p => p.StartDate <= ClosedDate && p.EndDate >= ClosedDate);
        if (february is not null && !string.Equals(february.Status, "Closed", StringComparison.OrdinalIgnoreCase))
        {
            await fiscal.HardClosePeriodAsync(february.Id);
        }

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

        var cash = await accounts.CreateAccountAsync(
            new CreateAccountRequest($"10{Unique()}", "Operating Bank", null, "Asset", null, false, null),
            default);
        _cashAccountCode = cash.Code;

        var expense = await accounts.CreateAccountAsync(
            new CreateAccountRequest($"51{Unique()}", "Purchases Expense", null, "Expense", null, false, null),
            default);
        _expenseAccountCode = expense.Code;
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
    public async Task PostPayment_FullAndPartialMultiBillAllocation_UpdatesBillsAndPostsBalancedJournal()
    {
        var supplierId = await CreateSupplierAsync("SUPPAY1");
        var productId = await CreateProductAsync("PAY1");
        var bill1 = await CreateAndPostBillAsync(supplierId, productId, 100m);
        var bill2 = await CreateAndPostBillAsync(supplierId, productId, 200m);

        await using var scope = _services!.CreateAsyncScope();
        var payments = scope.ServiceProvider.GetRequiredService<SupplierPaymentService>();
        var bills = scope.ServiceProvider.GetRequiredService<PurchaseBillService>();
        var accountingDb = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();

        // Total payment = 180: 100 (full) on bill1, 80 (partial) on bill2.
        var created = await payments.CreatePaymentAsync(
            new CreateSupplierPaymentRequest(
                supplierId,
                OpenDate,
                180m,
                _cashAccountCode,
                "BankTransfer",
                "USD",
                null,
                "REF-MULTI-1",
                "Multi-bill payment",
                [
                    new SupplierPaymentAllocationInput(bill1.Id, 100m),
                    new SupplierPaymentAllocationInput(bill2.Id, 80m)
                ]),
            null);

        Assert.Equal(SupplierPaymentStatus.Draft, created.Status);
        Assert.Equal(180m, created.AllocatedAmount);
        Assert.Equal(0m, created.UnallocatedAmount);
        Assert.Equal(2, created.Allocations.Count);

        var posted = await payments.PostPaymentAsync(created.Id, null);
        Assert.Equal(SupplierPaymentStatus.Posted, posted.Status);
        Assert.Equal(_apAccountCode, posted.PayableAccountCode);
        Assert.NotNull(posted.PostedJournalId);
        Assert.False(string.IsNullOrWhiteSpace(posted.PostedJournalNumber));
        Assert.NotNull(posted.PostedAtUtc);

        var updatedBill1 = await bills.GetBillByIdAsync(bill1.Id);
        var updatedBill2 = await bills.GetBillByIdAsync(bill2.Id);
        Assert.NotNull(updatedBill1);
        Assert.NotNull(updatedBill2);

        Assert.Equal(PurchaseBillStatus.Paid, updatedBill1!.Status);
        Assert.Equal(100m, updatedBill1.PaidAmount);
        Assert.Equal(0m, updatedBill1.OutstandingAmount);

        Assert.Equal(PurchaseBillStatus.PartiallyPaid, updatedBill2!.Status);
        Assert.Equal(80m, updatedBill2.PaidAmount);
        Assert.Equal(120m, updatedBill2.OutstandingAmount);

        var accountsByCode = await accountingDb.Accounts
            .AsNoTracking()
            .Where(a => a.Code == _apAccountCode || a.Code == _cashAccountCode)
            .ToDictionaryAsync(a => a.Code, a => a.Id);

        var journal = await accountingDb.JournalEntries
            .AsNoTracking()
            .Include(j => j.Lines)
            .SingleAsync(j => j.Id == posted.PostedJournalId!.Value);

        Assert.Equal(JournalStatus.Posted, journal.Status);
        Assert.Equal(180m, journal.TotalDebit);
        Assert.Equal(180m, journal.TotalCredit);
        Assert.Equal(180m, journal.Lines.Single(l => l.AccountId == accountsByCode[_apAccountCode]).Debit);
        Assert.Equal(180m, journal.Lines.Single(l => l.AccountId == accountsByCode[_cashAccountCode]).Credit);
    }

    [PostgresFact]
    public async Task PostPayment_WithUnappliedCredit_PostsFullAmountAndTracksUnallocatedAmount()
    {
        var supplierId = await CreateSupplierAsync("SUPUNAPP");
        var productId = await CreateProductAsync("UNAPP");
        var bill = await CreateAndPostBillAsync(supplierId, productId, 100m);

        await using var scope = _services!.CreateAsyncScope();
        var payments = scope.ServiceProvider.GetRequiredService<SupplierPaymentService>();
        var bills = scope.ServiceProvider.GetRequiredService<PurchaseBillService>();

        // Payment of 150 with only 100 allocated -> 50 unapplied credit.
        var created = await payments.CreatePaymentAsync(
            new CreateSupplierPaymentRequest(
                supplierId,
                OpenDate,
                150m,
                _cashAccountCode,
                "Wire",
                Allocations: [new SupplierPaymentAllocationInput(bill.Id, 100m)]),
            null);

        Assert.Equal(100m, created.AllocatedAmount);
        Assert.Equal(50m, created.UnallocatedAmount);

        var posted = await payments.PostPaymentAsync(created.Id, null);
        Assert.Equal(SupplierPaymentStatus.Posted, posted.Status);
        Assert.Equal(150m, posted.Amount);
        Assert.Equal(100m, posted.AllocatedAmount);
        Assert.Equal(50m, posted.UnallocatedAmount);

        var updatedBill = await bills.GetBillByIdAsync(bill.Id);
        Assert.Equal(PurchaseBillStatus.Paid, updatedBill!.Status);
        Assert.Equal(0m, updatedBill.OutstandingAmount);
    }

    [PostgresFact]
    public async Task CreateOrAllocatePayment_RejectsOverAllocationAgainstBillOrPaymentAmount()
    {
        var supplierId = await CreateSupplierAsync("SUPOVER");
        var productId = await CreateProductAsync("OVER");
        var bill = await CreateAndPostBillAsync(supplierId, productId, 100m);

        await using var scope = _services!.CreateAsyncScope();
        var payments = scope.ServiceProvider.GetRequiredService<SupplierPaymentService>();

        // Exceeds bill outstanding amount (120 > 100).
        var exBill = await Assert.ThrowsAsync<PurchasingDomainException>(() =>
            payments.CreatePaymentAsync(
                new CreateSupplierPaymentRequest(
                    supplierId,
                    OpenDate,
                    200m,
                    _cashAccountCode,
                    Allocations: [new SupplierPaymentAllocationInput(bill.Id, 120m)]),
                null));
        Assert.Equal(PurchasingErrorKind.Conflict, exBill.Kind);

        // Create unallocated draft of 50, then try to allocate 80 (> payment amount 50).
        var draft = await payments.CreatePaymentAsync(
            new CreateSupplierPaymentRequest(supplierId, OpenDate, 50m, _cashAccountCode),
            null);

        var exPayment = await Assert.ThrowsAsync<PurchasingDomainException>(() =>
            payments.AllocateAsync(
                draft.Id,
                new AllocateSupplierPaymentRequest([new SupplierPaymentAllocationInput(bill.Id, 80m)])));
        Assert.Equal(PurchasingErrorKind.Validation, exPayment.Kind);
    }

    [PostgresFact]
    public async Task CreateOrAllocatePayment_RejectsCrossSupplierBillAllocation()
    {
        var supplierA = await CreateSupplierAsync("SUPA");
        var supplierB = await CreateSupplierAsync("SUPB");
        var productId = await CreateProductAsync("XSUP");
        var billForB = await CreateAndPostBillAsync(supplierB, productId, 100m);

        await using var scope = _services!.CreateAsyncScope();
        var payments = scope.ServiceProvider.GetRequiredService<SupplierPaymentService>();

        var ex = await Assert.ThrowsAsync<PurchasingDomainException>(() =>
            payments.CreatePaymentAsync(
                new CreateSupplierPaymentRequest(
                    supplierA,
                    OpenDate,
                    100m,
                    _cashAccountCode,
                    Allocations: [new SupplierPaymentAllocationInput(billForB.Id, 100m)]),
                null));
        Assert.Equal(PurchasingErrorKind.Validation, ex.Kind);
    }

    [PostgresFact]
    public async Task CreateAndPostPayment_SupportsIdempotentReplay()
    {
        var supplierId = await CreateSupplierAsync("SUPIDEM");
        var productId = await CreateProductAsync("IDEM");
        var bill = await CreateAndPostBillAsync(supplierId, productId, 125m);

        await using var scope = _services!.CreateAsyncScope();
        var payments = scope.ServiceProvider.GetRequiredService<SupplierPaymentService>();
        var bills = scope.ServiceProvider.GetRequiredService<PurchaseBillService>();

        var createKey = $"create-spay-{Unique()}";
        var request = new CreateSupplierPaymentRequest(
            supplierId,
            OpenDate,
            125m,
            _cashAccountCode,
            Allocations: [new SupplierPaymentAllocationInput(bill.Id, 125m)]);

        var firstCreate = await payments.CreatePaymentAsync(request, createKey);
        var replayCreate = await payments.CreatePaymentAsync(request, createKey);
        Assert.Equal(firstCreate.Id, replayCreate.Id);
        Assert.Equal(firstCreate.PaymentNumber, replayCreate.PaymentNumber);

        var postKey = $"post-spay-{Unique()}";
        var firstPost = await payments.PostPaymentAsync(firstCreate.Id, postKey);
        var replayPost = await payments.PostPaymentAsync(firstCreate.Id, postKey);

        Assert.Equal(firstPost.Id, replayPost.Id);
        Assert.Equal(firstPost.PostedJournalId, replayPost.PostedJournalId);
        Assert.Equal(SupplierPaymentStatus.Posted, replayPost.Status);

        var updatedBill = await bills.GetBillByIdAsync(bill.Id);
        Assert.Equal(125m, updatedBill!.PaidAmount);
        Assert.Equal(0m, updatedBill.OutstandingAmount);
    }

    [PostgresFact]
    public async Task ReversePayment_ReversesBillPaidAmountsAndJournal_PreservingOriginalHistory()
    {
        var supplierId = await CreateSupplierAsync("SUPREV");
        var productId = await CreateProductAsync("REV");
        var bill = await CreateAndPostBillAsync(supplierId, productId, 150m);

        await using var scope = _services!.CreateAsyncScope();
        var payments = scope.ServiceProvider.GetRequiredService<SupplierPaymentService>();
        var bills = scope.ServiceProvider.GetRequiredService<PurchaseBillService>();
        var accountingDb = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();

        var created = await payments.CreatePaymentAsync(
            new CreateSupplierPaymentRequest(
                supplierId,
                OpenDate,
                150m,
                _cashAccountCode,
                Allocations: [new SupplierPaymentAllocationInput(bill.Id, 150m)]),
            null);

        var posted = await payments.PostPaymentAsync(created.Id, null);
        var reversed = await payments.ReversePaymentAsync(
            posted.Id,
            new ReverseSupplierPaymentRequest("Returned check", OpenDate.AddDays(1)));

        Assert.Equal(SupplierPaymentStatus.Reversed, reversed.Status);
        Assert.Equal(posted.PostedJournalId, reversed.PostedJournalId);
        Assert.Equal(posted.PostedJournalNumber, reversed.PostedJournalNumber);
        Assert.Equal(posted.PostedAtUtc, reversed.PostedAtUtc);
        Assert.NotNull(reversed.ReversedJournalId);
        Assert.NotEqual(posted.PostedJournalId, reversed.ReversedJournalId);
        Assert.NotNull(reversed.ReversedAtUtc);
        Assert.Equal("Returned check", reversed.ReversalReason);
        Assert.Single(reversed.Allocations);

        var updatedBill = await bills.GetBillByIdAsync(bill.Id);
        Assert.Equal(PurchaseBillStatus.Posted, updatedBill!.Status);
        Assert.Equal(0m, updatedBill.PaidAmount);
        Assert.Equal(150m, updatedBill.OutstandingAmount);

        var reversalJournal = await accountingDb.JournalEntries
            .AsNoTracking()
            .SingleAsync(j => j.Id == reversed.ReversedJournalId!.Value);
        Assert.Equal(JournalStatus.Posted, reversalJournal.Status);
        Assert.Equal(150m, reversalJournal.TotalDebit);
        Assert.Equal(150m, reversalJournal.TotalCredit);
    }

    [PostgresFact]
    public async Task PostPayment_RollsBackAtomicallyOnClosedFiscalPeriod()
    {
        var supplierId = await CreateSupplierAsync("SUPCLOSED");
        var productId = await CreateProductAsync("CLOSED");
        var bill = await CreateAndPostBillAsync(supplierId, productId, 90m);

        await using var scope = _services!.CreateAsyncScope();
        var payments = scope.ServiceProvider.GetRequiredService<SupplierPaymentService>();
        var purchasingDb = scope.ServiceProvider.GetRequiredService<PurchasingDbContext>();
        var accountingDb = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();

        var created = await payments.CreatePaymentAsync(
            new CreateSupplierPaymentRequest(
                supplierId,
                ClosedDate,
                90m,
                _cashAccountCode,
                Allocations: [new SupplierPaymentAllocationInput(bill.Id, 90m)]),
            null);

        var ex = await Assert.ThrowsAsync<PurchasingDomainException>(() =>
            payments.PostPaymentAsync(created.Id, null));
        Assert.Equal(PurchasingErrorKind.Conflict, ex.Kind);

        purchasingDb.ChangeTracker.Clear();
        var reloadedPayment = await purchasingDb.SupplierPayments.AsNoTracking().SingleAsync(p => p.Id == created.Id);
        var reloadedBill = await purchasingDb.PurchaseBills.AsNoTracking().SingleAsync(b => b.Id == bill.Id);

        Assert.Equal(SupplierPaymentStatus.Draft, reloadedPayment.Status);
        Assert.Null(reloadedPayment.PostedJournalId);
        Assert.Equal(PurchaseBillStatus.Posted, reloadedBill.Status);
        Assert.Equal(0m, reloadedBill.PaidAmount);
        Assert.Equal(90m, reloadedBill.OutstandingAmount);

        var anyJournal = await accountingDb.JournalEntries
            .AsNoTracking()
            .AnyAsync(j => j.SourceDocumentId == created.Id);
        Assert.False(anyJournal);
    }

    [PostgresFact]
    public async Task PostPayment_ConcurrentAllocationToSameBill_PreventsOverpayment()
    {
        var supplierId = await CreateSupplierAsync("SUPCONC");
        var productId = await CreateProductAsync("CONC");
        var bill = await CreateAndPostBillAsync(supplierId, productId, 100m);

        Guid payment1Id;
        Guid payment2Id;
        await using (var setupScope = _services!.CreateAsyncScope())
        {
            var payments = setupScope.ServiceProvider.GetRequiredService<SupplierPaymentService>();
            var p1 = await payments.CreatePaymentAsync(
                new CreateSupplierPaymentRequest(
                    supplierId,
                    OpenDate,
                    80m,
                    _cashAccountCode,
                    Allocations: [new SupplierPaymentAllocationInput(bill.Id, 80m)]),
                null);
            var p2 = await payments.CreatePaymentAsync(
                new CreateSupplierPaymentRequest(
                    supplierId,
                    OpenDate,
                    80m,
                    _cashAccountCode,
                    Allocations: [new SupplierPaymentAllocationInput(bill.Id, 80m)]),
                null);
            payment1Id = p1.Id;
            payment2Id = p2.Id;
        }

        async Task<bool> TryPostAsync(Guid paymentId)
        {
            await using var scope = _services!.CreateAsyncScope();
            var payments = scope.ServiceProvider.GetRequiredService<SupplierPaymentService>();
            try
            {
                await payments.PostPaymentAsync(paymentId, null);
                return true;
            }
            catch (PurchasingDomainException ex) when (ex.Kind == PurchasingErrorKind.Conflict)
            {
                return false;
            }
        }

        var results = await Task.WhenAll(TryPostAsync(payment1Id), TryPostAsync(payment2Id));
        Assert.Equal(1, results.Count(r => r));
        Assert.Equal(1, results.Count(r => !r));

        await using var verifyScope = _services!.CreateAsyncScope();
        var bills = verifyScope.ServiceProvider.GetRequiredService<PurchaseBillService>();
        var finalBill = await bills.GetBillByIdAsync(bill.Id);
        Assert.NotNull(finalBill);
        Assert.Equal(80m, finalBill!.PaidAmount);
        Assert.Equal(20m, finalBill.OutstandingAmount);
        Assert.Equal(PurchaseBillStatus.PartiallyPaid, finalBill.Status);
    }

    private async Task<Guid> CreateProductAsync(string prefix)
    {
        var tag = Unique();
        await using var scope = _services!.CreateAsyncScope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogService>();

        var category = await catalog.CreateCategoryAsync(new CreateCategoryRequest($"{prefix}Cat-{tag}", null, null), default);
        var unit = await catalog.CreateUnitAsync(new CreateUnitOfMeasureRequest("Each", $"U{tag[..5]}", 0), default);
        var product = await catalog.CreateProductAsync(new CreateProductRequest($"{prefix}-{tag}", $"{prefix} Item", null, category.Id, unit.Id), default);
        return product.Id;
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

    private async Task<PurchaseBillDto> CreateAndPostBillAsync(Guid supplierId, Guid productId, decimal amount)
    {
        await using var scope = _services!.CreateAsyncScope();
        var bills = scope.ServiceProvider.GetRequiredService<PurchaseBillService>();
        var created = await bills.CreateBillAsync(new CreatePurchaseBillRequest(
            supplierId,
            $"INV-{Unique()}",
            OpenDate,
            OpenDate.AddDays(30),
            "USD",
            _apAccountCode,
            null,
            null,
            [new CreatePurchaseBillLineInput(productId, 1m, amount, _expenseAccountCode)]));

        await bills.SubmitBillAsync(created.Id);
        return await bills.PostBillAsync(created.Id, null, null);
    }

    private static string Unique() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
}
