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
using OpenFlowErp.Modules.Organization;
using OpenFlowErp.Modules.Organization.Application;
using OpenFlowErp.Modules.Sales;
using OpenFlowErp.Modules.Sales.Application;
using OpenFlowErp.Modules.Sales.Domain;
using OpenFlowErp.Modules.Sales.Persistence;

namespace OpenFlowErp.Tests.Integration.Postgres;

public sealed class PostgresCustomerPaymentTests : IClassFixture<PostgresDatabaseFixture>, IAsyncLifetime
{
    private static readonly DateOnly OpenDate = new(2027, 3, 15);
    private static readonly DateOnly ClosedDate = new(2027, 2, 10);

    private readonly PostgresDatabaseFixture _database;
    private ServiceProvider? _services;

    public PostgresCustomerPaymentTests(PostgresDatabaseFixture database) => _database = database;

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
    public async Task Migrations_ApplyForCustomerPayments_AndModelHasNoPendingChanges()
    {
        await using var scope = _services!.CreateAsyncScope();
        var sales = scope.ServiceProvider.GetRequiredService<SalesDbContext>();

        Assert.False(sales.Database.HasPendingModelChanges());
        Assert.Empty(await sales.Database.GetPendingMigrationsAsync());
    }

    [PostgresFact]
    public async Task PostPayment_FullAndPartialMultiInvoiceAllocation_UpdatesInvoicesAndPostsBalancedJournal()
    {
        var (arCode, cashCode, revenueCode) = await EnsurePaymentAccountsAsync();
        var productId = await CreateProductAsync("PAY-MULTI");
        var customerId = await CreateCustomerAsync("Multi Invoice Customer");

        var invoice1 = await CreateAndPostInvoiceAsync(customerId, productId, revenueCode, unitPrice: 100m);
        var invoice2 = await CreateAndPostInvoiceAsync(customerId, productId, revenueCode, unitPrice: 200m);

        CustomerPaymentDetailDto created;
        await using (var scope = _services!.CreateAsyncScope())
        {
            var payments = scope.ServiceProvider.GetRequiredService<CustomerPaymentService>();
            created = await payments.CreatePaymentAsync(
                new CreateCustomerPaymentRequest(
                    customerId,
                    OpenDate,
                    "USD",
                    "BankTransfer",
                    "WIRE-1001",
                    "Settlement for two invoices",
                    150m,
                    cashCode,
                    ReceivableAccountCode: null,
                    [
                        new CustomerPaymentAllocationRequest(invoice1.Id, 100m),
                        new CustomerPaymentAllocationRequest(invoice2.Id, 50m)
                    ]),
                idempotencyKey: null);
        }

        Assert.Equal(CustomerPaymentStatus.Draft.ToString(), created.Status);
        Assert.Equal(150m, created.AllocatedAmount);
        Assert.Equal(0m, created.UnallocatedAmount);

        CustomerPaymentDetailDto posted;
        await using (var scope = _services!.CreateAsyncScope())
        {
            var payments = scope.ServiceProvider.GetRequiredService<CustomerPaymentService>();
            posted = await payments.PostPaymentAsync(created.Id, idempotencyKey: null);
        }

        Assert.Equal(CustomerPaymentStatus.Posted.ToString(), posted.Status);
        Assert.Equal(arCode, posted.ReceivableAccountCode);
        Assert.NotNull(posted.PostedJournalId);
        Assert.NotNull(posted.PostedJournalNumber);
        Assert.NotNull(posted.PostedAtUtc);

        await using (var scope = _services!.CreateAsyncScope())
        {
            var salesDb = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
            var inv1 = await salesDb.SalesInvoices.AsNoTracking().SingleAsync(i => i.Id == invoice1.Id);
            var inv2 = await salesDb.SalesInvoices.AsNoTracking().SingleAsync(i => i.Id == invoice2.Id);

            Assert.Equal(SalesInvoiceStatus.Paid, inv1.Status);
            Assert.Equal(100m, inv1.PaidAmount);
            Assert.Equal(0m, inv1.OutstandingAmount);

            Assert.Equal(SalesInvoiceStatus.PartiallyPaid, inv2.Status);
            Assert.Equal(50m, inv2.PaidAmount);
            Assert.Equal(150m, inv2.OutstandingAmount);

            var accountingDb = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
            var journal = await accountingDb.JournalEntries
                .AsNoTracking()
                .Include(j => j.Lines)
                .SingleAsync(j => j.Id == posted.PostedJournalId!.Value);

            Assert.Equal(JournalStatus.Posted, journal.Status);
            Assert.Equal("sales", journal.SourceModule);
            Assert.Equal("CustomerPayment", journal.SourceDocumentType);
            Assert.Equal(posted.Id, journal.SourceDocumentId);

            var cashAccountId = await accountingDb.Accounts
                .Where(a => a.Code == cashCode)
                .Select(a => a.Id)
                .SingleAsync();
            var arAccountId = await accountingDb.Accounts
                .Where(a => a.Code == arCode)
                .Select(a => a.Id)
                .SingleAsync();
            Assert.Equal(150m, journal.Lines.Where(l => l.AccountId == cashAccountId).Sum(l => l.Debit));
            Assert.Equal(150m, journal.Lines.Where(l => l.AccountId == arAccountId).Sum(l => l.Credit));
        }
    }

    [PostgresFact]
    public async Task PostPayment_WithUnappliedCredit_AndSubsequentAllocation_UpdatesInvoiceWithoutDoublePostingGL()
    {
        var (_, cashCode, revenueCode) = await EnsurePaymentAccountsAsync();
        var productId = await CreateProductAsync("PAY-UNAPPLIED");
        var customerId = await CreateCustomerAsync("Unapplied Credit Customer");
        var invoice = await CreateAndPostInvoiceAsync(customerId, productId, revenueCode, unitPrice: 100m);

        CustomerPaymentDetailDto posted;
        await using (var scope = _services!.CreateAsyncScope())
        {
            var payments = scope.ServiceProvider.GetRequiredService<CustomerPaymentService>();
            var draft = await payments.CreatePaymentAsync(
                new CreateCustomerPaymentRequest(
                    customerId,
                    OpenDate,
                    "USD",
                    "Check",
                    "CHK-2001",
                    "On-account receipt",
                    150m,
                    cashCode),
                idempotencyKey: null);

            posted = await payments.PostPaymentAsync(draft.Id, idempotencyKey: null);
        }

        Assert.Equal(0m, posted.AllocatedAmount);
        Assert.Equal(150m, posted.UnallocatedAmount);

        CustomerPaymentDetailDto allocated;
        await using (var scope = _services!.CreateAsyncScope())
        {
            var payments = scope.ServiceProvider.GetRequiredService<CustomerPaymentService>();
            allocated = await payments.AllocateAsync(
                posted.Id,
                new AllocateCustomerPaymentRequest([new CustomerPaymentAllocationRequest(invoice.Id, 100m)]));
        }

        Assert.Equal(CustomerPaymentStatus.Posted.ToString(), allocated.Status);
        Assert.Equal(100m, allocated.AllocatedAmount);
        Assert.Equal(50m, allocated.UnallocatedAmount);
        Assert.Single(allocated.Allocations);

        await using (var scope = _services!.CreateAsyncScope())
        {
            var salesDb = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
            var accountingDb = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();

            var savedInv = await salesDb.SalesInvoices.AsNoTracking().SingleAsync(i => i.Id == invoice.Id);
            Assert.Equal(SalesInvoiceStatus.Paid, savedInv.Status);
            Assert.Equal(100m, savedInv.PaidAmount);
            Assert.Equal(0m, savedInv.OutstandingAmount);

            var journalCount = await accountingDb.JournalEntries
                .CountAsync(j => j.SourceDocumentType == "CustomerPayment" && j.SourceDocumentId == posted.Id);
            Assert.Equal(1, journalCount);
        }
    }

    [PostgresFact]
    public async Task AllocateAndCreate_RejectsOverAllocation_AndCrossCustomerAllocation()
    {
        var (_, cashCode, revenueCode) = await EnsurePaymentAccountsAsync();
        var productId = await CreateProductAsync("PAY-VALID");
        var customerA = await CreateCustomerAsync("Customer A");
        var customerB = await CreateCustomerAsync("Customer B");

        var invoiceA = await CreateAndPostInvoiceAsync(customerA, productId, revenueCode, unitPrice: 100m);
        var invoiceB = await CreateAndPostInvoiceAsync(customerB, productId, revenueCode, unitPrice: 100m);

        await using var scope = _services!.CreateAsyncScope();
        var payments = scope.ServiceProvider.GetRequiredService<CustomerPaymentService>();

        var overInvoiceEx = await Assert.ThrowsAsync<SalesDomainException>(() =>
            payments.CreatePaymentAsync(
                new CreateCustomerPaymentRequest(
                    customerA,
                    OpenDate,
                    "USD",
                    "Cash",
                    null,
                    null,
                    150m,
                    cashCode,
                    null,
                    [new CustomerPaymentAllocationRequest(invoiceA.Id, 120m)]),
                null));
        Assert.Equal(SalesErrorKind.Conflict, overInvoiceEx.Kind);

        var overPaymentEx = await Assert.ThrowsAsync<SalesDomainException>(() =>
            payments.CreatePaymentAsync(
                new CreateCustomerPaymentRequest(
                    customerA,
                    OpenDate,
                    "USD",
                    "Cash",
                    null,
                    null,
                    50m,
                    cashCode,
                    null,
                    [new CustomerPaymentAllocationRequest(invoiceA.Id, 80m)]),
                null));
        Assert.Equal(SalesErrorKind.Conflict, overPaymentEx.Kind);

        var crossCustomerEx = await Assert.ThrowsAsync<SalesDomainException>(() =>
            payments.CreatePaymentAsync(
                new CreateCustomerPaymentRequest(
                    customerA,
                    OpenDate,
                    "USD",
                    "Cash",
                    null,
                    null,
                    100m,
                    cashCode,
                    null,
                    [new CustomerPaymentAllocationRequest(invoiceB.Id, 100m)]),
                null));
        Assert.Equal(SalesErrorKind.Conflict, crossCustomerEx.Kind);
    }

    [PostgresFact]
    public async Task CreatePayment_WithSameIdempotencyKey_ReplaysExistingPaymentWithoutDuplication()
    {
        var (_, cashCode, _) = await EnsurePaymentAccountsAsync();
        var customerId = await CreateCustomerAsync("Idempotent Customer");
        var key = $"pay-idem-{Guid.NewGuid():N}";

        await using var scope = _services!.CreateAsyncScope();
        var payments = scope.ServiceProvider.GetRequiredService<CustomerPaymentService>();
        var request = new CreateCustomerPaymentRequest(
            customerId,
            OpenDate,
            "USD",
            "BankTransfer",
            "REF-IDEM",
            null,
            75m,
            cashCode);

        var first = await payments.CreatePaymentAsync(request, key);
        var second = await payments.CreatePaymentAsync(request, key);

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(first.PaymentNumber, second.PaymentNumber);

        var salesDb = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
        Assert.Equal(1, await salesDb.CustomerPayments.CountAsync(p => p.IdempotencyKey == key));
    }

    [PostgresFact]
    public async Task ReversePayment_ReversesInvoiceBalancesAndJournal_WhilePreservingHistory()
    {
        var (_, cashCode, revenueCode) = await EnsurePaymentAccountsAsync();
        var productId = await CreateProductAsync("PAY-REV");
        var customerId = await CreateCustomerAsync("Reversal Customer");
        var invoice = await CreateAndPostInvoiceAsync(customerId, productId, revenueCode, unitPrice: 120m);

        CustomerPaymentDetailDto posted;
        await using (var scope = _services!.CreateAsyncScope())
        {
            var payments = scope.ServiceProvider.GetRequiredService<CustomerPaymentService>();
            var draft = await payments.CreatePaymentAsync(
                new CreateCustomerPaymentRequest(
                    customerId,
                    OpenDate,
                    "USD",
                    "Check",
                    "CHK-BOUNCE",
                    null,
                    120m,
                    cashCode,
                    null,
                    [new CustomerPaymentAllocationRequest(invoice.Id, 120m)]),
                null);

            posted = await payments.PostPaymentAsync(draft.Id, null);
        }

        CustomerPaymentDetailDto reversed;
        await using (var scope = _services!.CreateAsyncScope())
        {
            var payments = scope.ServiceProvider.GetRequiredService<CustomerPaymentService>();
            reversed = await payments.ReversePaymentAsync(
                posted.Id,
                new ReverseCustomerPaymentRequest("Bounced check", OpenDate.AddDays(1)));
        }

        Assert.Equal(CustomerPaymentStatus.Reversed.ToString(), reversed.Status);
        Assert.Equal(posted.PostedJournalId, reversed.PostedJournalId);
        Assert.NotNull(reversed.ReversedJournalId);
        Assert.NotNull(reversed.ReversedAtUtc);
        Assert.Equal("Bounced check", reversed.ReversalReason);
        Assert.Single(reversed.Allocations);
        Assert.Equal(120m, reversed.AllocatedAmount);

        await using (var scope = _services!.CreateAsyncScope())
        {
            var salesDb = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
            var accountingDb = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();

            var savedInv = await salesDb.SalesInvoices.AsNoTracking().SingleAsync(i => i.Id == invoice.Id);
            Assert.Equal(SalesInvoiceStatus.Posted, savedInv.Status);
            Assert.Equal(0m, savedInv.PaidAmount);
            Assert.Equal(120m, savedInv.OutstandingAmount);

            var reversalJournal = await accountingDb.JournalEntries
                .AsNoTracking()
                .SingleAsync(j => j.Id == reversed.ReversedJournalId!.Value);
            Assert.Equal(posted.PostedJournalId, reversalJournal.ReversesJournalId);
        }
    }

    [PostgresFact]
    public async Task PostPayment_RollsBackInvoiceBalancesAndPayment_WhenClosedPeriodFailsJournalPosting()
    {
        var (_, cashCode, revenueCode) = await EnsurePaymentAccountsAsync();
        var productId = await CreateProductAsync("PAY-ROLL");
        var customerId = await CreateCustomerAsync("Rollback Payment Customer");
        var invoice = await CreateAndPostInvoiceAsync(customerId, productId, revenueCode, unitPrice: 100m);

        CustomerPaymentDetailDto draft;
        await using (var scope = _services!.CreateAsyncScope())
        {
            var payments = scope.ServiceProvider.GetRequiredService<CustomerPaymentService>();
            draft = await payments.CreatePaymentAsync(
                new CreateCustomerPaymentRequest(
                    customerId,
                    ClosedDate,
                    "USD",
                    "Cash",
                    null,
                    null,
                    100m,
                    cashCode,
                    null,
                    [new CustomerPaymentAllocationRequest(invoice.Id, 100m)]),
                null);
        }

        await using (var scope = _services!.CreateAsyncScope())
        {
            var payments = scope.ServiceProvider.GetRequiredService<CustomerPaymentService>();
            await Assert.ThrowsAsync<AccountingDomainException>(() =>
                payments.PostPaymentAsync(draft.Id, null));
        }

        await using (var scope = _services!.CreateAsyncScope())
        {
            var salesDb = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
            var accountingDb = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();

            var savedPayment = await salesDb.CustomerPayments.AsNoTracking().SingleAsync(p => p.Id == draft.Id);
            Assert.Equal(CustomerPaymentStatus.Draft, savedPayment.Status);
            Assert.Null(savedPayment.PostedJournalId);

            var savedInv = await salesDb.SalesInvoices.AsNoTracking().SingleAsync(i => i.Id == invoice.Id);
            Assert.Equal(SalesInvoiceStatus.Posted, savedInv.Status);
            Assert.Equal(0m, savedInv.PaidAmount);
            Assert.Equal(100m, savedInv.OutstandingAmount);

            Assert.False(await accountingDb.JournalEntries.AnyAsync(
                j => j.SourceDocumentType == "CustomerPayment" && j.SourceDocumentId == draft.Id));
        }
    }

    [PostgresFact]
    public async Task ConcurrentPaymentPosting_AgainstSameInvoice_PreventsOverpaymentViaOptimisticConcurrency()
    {
        var (_, cashCode, revenueCode) = await EnsurePaymentAccountsAsync();
        var productId = await CreateProductAsync("PAY-CONC");
        var customerId = await CreateCustomerAsync("Concurrent Payment Customer");
        var invoice = await CreateAndPostInvoiceAsync(customerId, productId, revenueCode, unitPrice: 100m);

        Guid paymentAId;
        Guid paymentBId;
        await using (var scope = _services!.CreateAsyncScope())
        {
            var payments = scope.ServiceProvider.GetRequiredService<CustomerPaymentService>();
            var pA = await payments.CreatePaymentAsync(
                new CreateCustomerPaymentRequest(
                    customerId, OpenDate, "USD", "BankTransfer", "CONC-A", null, 80m, cashCode, null,
                    [new CustomerPaymentAllocationRequest(invoice.Id, 80m)]),
                null);
            var pB = await payments.CreatePaymentAsync(
                new CreateCustomerPaymentRequest(
                    customerId, OpenDate, "USD", "BankTransfer", "CONC-B", null, 80m, cashCode, null,
                    [new CustomerPaymentAllocationRequest(invoice.Id, 80m)]),
                null);
            paymentAId = pA.Id;
            paymentBId = pB.Id;
        }

        async Task<bool> TryPostAsync(Guid paymentId)
        {
            await using var scope = _services!.CreateAsyncScope();
            var payments = scope.ServiceProvider.GetRequiredService<CustomerPaymentService>();
            try
            {
                await payments.PostPaymentAsync(paymentId, null);
                return true;
            }
            catch (SalesDomainException ex) when (ex.Kind == SalesErrorKind.Conflict)
            {
                return false;
            }
        }

        var results = await Task.WhenAll(TryPostAsync(paymentAId), TryPostAsync(paymentBId));
        Assert.Equal(1, results.Count(r => r));
        Assert.Equal(1, results.Count(r => !r));

        await using (var scope = _services!.CreateAsyncScope())
        {
            var salesDb = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
            var savedInv = await salesDb.SalesInvoices.AsNoTracking().SingleAsync(i => i.Id == invoice.Id);
            Assert.Equal(SalesInvoiceStatus.PartiallyPaid, savedInv.Status);
            Assert.Equal(80m, savedInv.PaidAmount);
            Assert.Equal(20m, savedInv.OutstandingAmount);
        }
    }

    private async Task<(string ArCode, string CashCode, string RevenueCode)> EnsurePaymentAccountsAsync()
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

        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var cash = await accounts.CreateAccountAsync(
            new CreateAccountRequest($"10{suffix}", "Cash at Bank", null, "Asset", null, false, null),
            CancellationToken.None);
        var rev = await accounts.CreateAccountAsync(
            new CreateAccountRequest($"40{suffix}", "Sales Revenue", null, "Revenue", null, false, null),
            CancellationToken.None);

        return (arCode, cash.Code, rev.Code);
    }

    private async Task<Guid> CreateCustomerAsync(string name)
    {
        await using var scope = _services!.CreateAsyncScope();
        var customers = scope.ServiceProvider.GetRequiredService<CustomerService>();
        var customer = await customers.CreateCustomerAsync(new CreateCustomerRequest(
            $"C-{Guid.NewGuid():N}"[..12], name, null, null, null, null, null, 30, null));
        return customer.Id;
    }

    private async Task<Guid> CreateProductAsync(string prefix)
    {
        await using var scope = _services!.CreateAsyncScope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogService>();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var category = await catalog.CreateCategoryAsync(new CreateCategoryRequest($"{prefix}-Cat-{suffix}", null, null), CancellationToken.None);
        var unit = await catalog.CreateUnitAsync(new CreateUnitOfMeasureRequest("Each", $"e{suffix}"[..8], 2), CancellationToken.None);
        var product = await catalog.CreateProductAsync(
            new CreateProductRequest($"{prefix}-{suffix}", $"{prefix} Item", null, category.Id, unit.Id), CancellationToken.None);
        return product.Id;
    }

    private async Task<SalesInvoiceDetailDto> CreateAndPostInvoiceAsync(
        Guid customerId,
        Guid productId,
        string revenueAccountCode,
        decimal unitPrice)
    {
        await using var scope = _services!.CreateAsyncScope();
        var invoices = scope.ServiceProvider.GetRequiredService<SalesInvoiceService>();
        var created = await invoices.CreateInvoiceAsync(new CreateSalesInvoiceRequest(
            customerId,
            null,
            OpenDate,
            OpenDate.AddDays(30),
            "USD",
            null,
            null,
            ReceivableAccountCode: null,
            TaxAccountCode: null,
            [new CreateSalesInvoiceLineRequest(productId, 1m, unitPrice, 0m, 0m, revenueAccountCode)]));

        return await invoices.PostInvoiceAsync(created.Id, $"post-{created.Id}", null);
    }
}
