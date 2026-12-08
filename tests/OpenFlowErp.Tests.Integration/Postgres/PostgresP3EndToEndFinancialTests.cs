using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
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
using OpenFlowErp.Modules.Identity;
using OpenFlowErp.Modules.Identity.Security;
using OpenFlowErp.Modules.Inventory;
using OpenFlowErp.Modules.Inventory.Application;
using OpenFlowErp.Modules.Inventory.Contracts;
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

public sealed class PostgresP3EndToEndFinancialTests : IClassFixture<PostgresDatabaseFixture>, IAsyncLifetime
{
    private static readonly DateOnly OpenDate = new(2027, 3, 15);
    private static readonly DateOnly ClosedDate = new(2027, 2, 15);

    private const string ArAccountCode = "1100";
    private const string InputTaxAccountCode = "1200";
    private const string ApAccountCode = "2100";
    private const string SalesTaxAccountCode = "2200";
    private const string RevenueAccountCode = "4100";
    private const string ExpenseAccountCode = "5100";

    private readonly PostgresDatabaseFixture _database;
    private ServiceProvider? _services;

    private Guid _arAccountId;
    private Guid _apAccountId;
    private Guid _revenueAccountId;
    private Guid _expenseAccountId;
    private Guid _salesTaxAccountId;
    private Guid _inputTaxAccountId;

    public PostgresP3EndToEndFinancialTests(PostgresDatabaseFixture database) => _database = database;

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
        services.AddSingleton<IHostEnvironment>(new TestHostEnvironment());
        services.AddPermissionAuthorization();
        services.AddDatabaseInfrastructure(configuration);
        services.AddModule<IdentityModule>(configuration);
        services.AddModule<OrganizationModule>(configuration);
        services.AddModule<CatalogModule>(configuration);
        services.AddModule<InventoryModule>(configuration);
        services.AddModule<AccountingModule>(configuration);
        services.AddModule<PurchasingModule>(configuration);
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

        await SeedChartOfAccountsAsync(scope.ServiceProvider.GetRequiredService<AccountService>());
    }

    public async Task DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task Scenario1_SalesOrderToDeliveryToInvoiceToJournalToGeneralLedger()
    {
        var (productId, warehouseId) = await CreateProductAndWarehouseAsync("E2E-SO");
        await StockAsync(productId, warehouseId, 20m, 5m);
        var order = await CreateConfirmedSalesOrderAsync((productId, 4m, 25m, 0m));
        var orderLineId = order.Lines.Single().Id;

        await DeliverAsync(order.Id, new RecordDeliveryRequest(
            warehouseId, null, null, null, $"dlv-{Guid.NewGuid():N}",
            [new RecordDeliveryLineRequest(orderLineId, 4m)]));

        SalesInvoiceDetailDto posted;
        await using (var scope = _services!.CreateAsyncScope())
        {
            var invoices = scope.ServiceProvider.GetRequiredService<SalesInvoiceService>();
            var created = await invoices.CreateInvoiceFromOrderAsync(order.Id, new CreateSalesInvoiceFromOrderRequest(
                OpenDate, null, null, "E2E Sales Invoice", null, null,
                [new CreateSalesInvoiceFromOrderLineRequest(orderLineId, 4m, 0m, RevenueAccountCode)]));

            await invoices.SubmitInvoiceAsync(created.Id);
            posted = await invoices.PostInvoiceAsync(created.Id, $"post-sinv-{created.Id}", null);
        }

        Assert.Equal("Posted", posted.Status);
        Assert.NotNull(posted.PostedJournalId);
        Assert.Equal(100m, posted.GrandTotal);

        await using (var scope = _services!.CreateAsyncScope())
        {
            var journals = scope.ServiceProvider.GetRequiredService<JournalService>();
            var reporting = scope.ServiceProvider.GetRequiredService<FinancialReportingService>();

            var journal = await journals.GetJournalByIdAsync(posted.PostedJournalId!.Value, CancellationToken.None);
            Assert.NotNull(journal);
            Assert.Equal("Posted", journal!.Status);
            Assert.Equal("sales", journal.SourceModule);
            Assert.Equal(100m, journal.TotalDebit);
            Assert.Equal(100m, journal.TotalCredit);

            var arLedger = await reporting.GetGeneralLedgerAsync(
                _arAccountId, OpenDate, OpenDate, null, 1, 50, CancellationToken.None);
            Assert.Contains(arLedger.Lines.Items, l =>
                l.JournalEntryId == journal.Id && l.Debit == 100m && l.Credit == 0m);

            var revLedger = await reporting.GetGeneralLedgerAsync(
                _revenueAccountId, OpenDate, OpenDate, null, 1, 50, CancellationToken.None);
            Assert.Contains(revLedger.Lines.Items, l =>
                l.JournalEntryId == journal.Id && l.Debit == 0m && l.Credit == 100m);
        }
    }

    [PostgresFact]
    public async Task Scenario2_PurchaseOrderToGoodsReceiptToBillToJournalToGeneralLedger()
    {
        var (productId, warehouseId) = await CreateProductAndWarehouseAsync("E2E-PO");
        var po = await CreateSubmittedPurchaseOrderAsync(productId, 5m, 12m);
        var poLineId = po.Lines.Single().Id;

        var grn = await ReceiveAsync(po.Id, new ReceivePurchaseOrderRequest(
            warehouseId, null, OpenDate, null, null,
            [new ReceivePurchaseOrderLineRequest(poLineId, 5m)],
            $"grn-{Guid.NewGuid():N}"));

        PurchaseBillDto posted;
        await using (var scope = _services!.CreateAsyncScope())
        {
            var bills = scope.ServiceProvider.GetRequiredService<PurchaseBillService>();
            var created = await bills.CreateBillFromOrderAsync(po.Id, new CreatePurchaseBillFromOrderRequest(
                $"SUP-INV-{Guid.NewGuid():N}"[..16],
                OpenDate, null, null, null, "E2E Purchase Bill",
                [new CreatePurchaseBillFromOrderLineInput(poLineId, 5m, ExpenseAccountCode, GoodsReceiptLineId: grn.Lines.Single().Id)],
                grn.Id));

            await bills.SubmitBillAsync(created.Id);
            posted = await bills.PostBillAsync(created.Id, $"post-pbill-{created.Id}", null);
        }

        Assert.Equal(PurchaseBillStatus.Posted, posted.Status);
        Assert.NotNull(posted.PostedJournalId);
        Assert.Equal(60m, posted.GrandTotal);

        await using (var scope = _services!.CreateAsyncScope())
        {
            var journals = scope.ServiceProvider.GetRequiredService<JournalService>();
            var reporting = scope.ServiceProvider.GetRequiredService<FinancialReportingService>();

            var journal = await journals.GetJournalByIdAsync(posted.PostedJournalId!.Value, CancellationToken.None);
            Assert.NotNull(journal);
            Assert.Equal("Posted", journal!.Status);
            Assert.Equal("purchasing", journal.SourceModule);
            Assert.Equal(60m, journal.TotalDebit);
            Assert.Equal(60m, journal.TotalCredit);

            var expLedger = await reporting.GetGeneralLedgerAsync(
                _expenseAccountId, OpenDate, OpenDate, null, 1, 50, CancellationToken.None);
            Assert.Contains(expLedger.Lines.Items, l =>
                l.JournalEntryId == journal.Id && l.Debit == 60m && l.Credit == 0m);

            var apLedger = await reporting.GetGeneralLedgerAsync(
                _apAccountId, OpenDate, OpenDate, null, 1, 50, CancellationToken.None);
            Assert.Contains(apLedger.Lines.Items, l =>
                l.JournalEntryId == journal.Id && l.Debit == 0m && l.Credit == 60m);
        }
    }

    [PostgresFact]
    public async Task Scenario3_PartialInvoicingAndPartialBilling_EnforceRemainingQuantities()
    {
        var (productId, warehouseId) = await CreateProductAndWarehouseAsync("PART");
        await StockAsync(productId, warehouseId, 20m, 4m);

        // Partial Sales Invoicing
        var so = await CreateConfirmedSalesOrderAsync((productId, 10m, 15m, 0m));
        var soLineId = so.Lines.Single().Id;
        await DeliverAsync(so.Id, new RecordDeliveryRequest(
            warehouseId, null, null, null, $"dlv-{Guid.NewGuid():N}",
            [new RecordDeliveryLineRequest(soLineId, 10m)]));

        await using (var scope = _services!.CreateAsyncScope())
        {
            var invoices = scope.ServiceProvider.GetRequiredService<SalesInvoiceService>();
            var first = await invoices.CreateInvoiceFromOrderAsync(so.Id, new CreateSalesInvoiceFromOrderRequest(
                OpenDate, null, null, null, null, null,
                [new CreateSalesInvoiceFromOrderLineRequest(soLineId, 4m, 0m, RevenueAccountCode)]));
            await invoices.SubmitInvoiceAsync(first.Id);
            var postedFirst = await invoices.PostInvoiceAsync(first.Id, null, null);
            Assert.Equal(60m, postedFirst.GrandTotal);

            var second = await invoices.CreateInvoiceFromOrderAsync(so.Id, new CreateSalesInvoiceFromOrderRequest(
                OpenDate, null, null, null, null, null,
                [new CreateSalesInvoiceFromOrderLineRequest(soLineId, 6m, 0m, RevenueAccountCode)]));
            await invoices.SubmitInvoiceAsync(second.Id);
            var postedSecond = await invoices.PostInvoiceAsync(second.Id, null, null);
            Assert.Equal(90m, postedSecond.GrandTotal);

            await Assert.ThrowsAsync<SalesDomainException>(() =>
                invoices.CreateInvoiceFromOrderAsync(so.Id, new CreateSalesInvoiceFromOrderRequest(
                    OpenDate, null, null, null, null, null,
                    [new CreateSalesInvoiceFromOrderLineRequest(soLineId, 1m, 0m, RevenueAccountCode)])));
        }

        // Partial Purchase Billing
        var po = await CreateSubmittedPurchaseOrderAsync(productId, 10m, 8m);
        var poLineId = po.Lines.Single().Id;
        await ReceiveAsync(po.Id, new ReceivePurchaseOrderRequest(
            warehouseId, null, OpenDate, null, null,
            [new ReceivePurchaseOrderLineRequest(poLineId, 10m)],
            $"grn-{Guid.NewGuid():N}"));

        await using (var scope = _services!.CreateAsyncScope())
        {
            var bills = scope.ServiceProvider.GetRequiredService<PurchaseBillService>();
            var bill1 = await bills.CreateBillFromOrderAsync(po.Id, new CreatePurchaseBillFromOrderRequest(
                $"P1-{Guid.NewGuid():N}"[..12], OpenDate, null, null, null, null,
                [new CreatePurchaseBillFromOrderLineInput(poLineId, 4m, ExpenseAccountCode)]));
            await bills.SubmitBillAsync(bill1.Id);
            var postedBill1 = await bills.PostBillAsync(bill1.Id, null, null);
            Assert.Equal(32m, postedBill1.GrandTotal);

            var bill2 = await bills.CreateBillFromOrderAsync(po.Id, new CreatePurchaseBillFromOrderRequest(
                $"P2-{Guid.NewGuid():N}"[..12], OpenDate, null, null, null, null,
                [new CreatePurchaseBillFromOrderLineInput(poLineId, 6m, ExpenseAccountCode)]));
            await bills.SubmitBillAsync(bill2.Id);
            var postedBill2 = await bills.PostBillAsync(bill2.Id, null, null);
            Assert.Equal(48m, postedBill2.GrandTotal);

            await Assert.ThrowsAsync<PurchasingDomainException>(() =>
                bills.CreateBillFromOrderAsync(po.Id, new CreatePurchaseBillFromOrderRequest(
                    $"P3-{Guid.NewGuid():N}"[..12], OpenDate, null, null, null, null,
                    [new CreatePurchaseBillFromOrderLineInput(poLineId, 1m, ExpenseAccountCode)])));
        }
    }

    [PostgresFact]
    public async Task Scenario4_TaxCalculationAndPosting_DebitsAndCreditsIncludeTaxLines()
    {
        var (productId, _) = await CreateProductAndWarehouseAsync("TAX");
        var customerId = await CreateCustomerAsync();
        var supplierId = await CreateSupplierAsync();

        await using (var scope = _services!.CreateAsyncScope())
        {
            var invoices = scope.ServiceProvider.GetRequiredService<SalesInvoiceService>();
            var bills = scope.ServiceProvider.GetRequiredService<PurchaseBillService>();
            var journals = scope.ServiceProvider.GetRequiredService<JournalService>();

            // Sales Invoice: Qty 2 * 100 - 20 discount = 180 subtotal; 10% tax = 18; GrandTotal = 198
            var inv = await invoices.CreateInvoiceAsync(new CreateSalesInvoiceRequest(
                customerId, null, OpenDate, null, "USD", null, null, ArAccountCode, SalesTaxAccountCode,
                [new CreateSalesInvoiceLineRequest(productId, 2m, 100m, 20m, 10m, RevenueAccountCode)]));
            Assert.Equal(180m, inv.Subtotal);
            Assert.Equal(18m, inv.TaxTotal);
            Assert.Equal(198m, inv.GrandTotal);

            await invoices.SubmitInvoiceAsync(inv.Id);
            var postedInv = await invoices.PostInvoiceAsync(inv.Id, null, null);
            var invJournal = await journals.GetJournalByIdAsync(postedInv.PostedJournalId!.Value, CancellationToken.None);

            Assert.NotNull(invJournal);
            Assert.Equal(198m, invJournal!.TotalDebit);
            Assert.Equal(198m, invJournal.TotalCredit);
            Assert.Contains(invJournal.Lines, l => l.AccountId == _arAccountId && l.Debit == 198m);
            Assert.Contains(invJournal.Lines, l => l.AccountId == _revenueAccountId && l.Credit == 180m);
            Assert.Contains(invJournal.Lines, l => l.AccountId == _salesTaxAccountId && l.Credit == 18m);

            // Purchase Bill: Qty 5 * 50 - 10 discount = 240 subtotal; 5% tax = 12; GrandTotal = 252
            var bill = await bills.CreateBillAsync(new CreatePurchaseBillRequest(
                supplierId, $"TAX-SUP-{Guid.NewGuid():N}"[..16], OpenDate, null, "USD",
                ApAccountCode, InputTaxAccountCode, null,
                [new CreatePurchaseBillLineInput(productId, 5m, 50m, ExpenseAccountCode, 10m, 5m)]));
            Assert.Equal(240m, bill.Subtotal);
            Assert.Equal(12m, bill.TaxTotal);
            Assert.Equal(252m, bill.GrandTotal);

            await bills.SubmitBillAsync(bill.Id);
            var postedBill = await bills.PostBillAsync(bill.Id, null, null);
            var billJournal = await journals.GetJournalByIdAsync(postedBill.PostedJournalId!.Value, CancellationToken.None);

            Assert.NotNull(billJournal);
            Assert.Equal(252m, billJournal!.TotalDebit);
            Assert.Equal(252m, billJournal.TotalCredit);
            Assert.Contains(billJournal.Lines, l => l.AccountId == _expenseAccountId && l.Debit == 240m);
            Assert.Contains(billJournal.Lines, l => l.AccountId == _inputTaxAccountId && l.Debit == 12m);
            Assert.Contains(billJournal.Lines, l => l.AccountId == _apAccountId && l.Credit == 252m);
        }
    }

    [PostgresFact]
    public async Task Scenario5_IdempotentJournalPosting_ReplaysSameKeyWithoutDuplicateJournal()
    {
        var idempotencyKey = $"idem-fin-{Guid.NewGuid():N}";
        var docId = Guid.NewGuid();

        await using var scope = _services!.CreateAsyncScope();
        var posting = scope.ServiceProvider.GetRequiredService<IAccountingPostingService>();
        var accountingDb = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();

        var cmd = new PostJournalCommand(
            OpenDate,
            "Idempotent Financial Posting",
            "Sales",
            "SalesInvoice",
            docId,
            "SINV-IDEM-001",
            [
                new PostJournalLineCommand(ArAccountCode, 75m, 0m, "AR"),
                new PostJournalLineCommand(RevenueAccountCode, 0m, 75m, "Revenue")
            ]);

        var first = await posting.PostJournalAsync(idempotencyKey, cmd, CancellationToken.None);
        var replay = await posting.PostJournalAsync(idempotencyKey, cmd, CancellationToken.None);

        Assert.Equal(first.JournalEntryId, replay.JournalEntryId);
        Assert.Equal(first.JournalNumber, replay.JournalNumber);
        Assert.Equal(1, await accountingDb.JournalEntries.CountAsync(j => j.SourceDocumentId == docId));
    }

    [PostgresFact]
    public async Task Scenario6_DuplicatePostingAndDuplicateSupplierInvoiceReference_AreRejected()
    {
        var (productId, _) = await CreateProductAndWarehouseAsync("DUP");
        var customerId = await CreateCustomerAsync();
        var supplierId = await CreateSupplierAsync();
        var supplierInvNo = $"SUP-DUP-{Guid.NewGuid():N}"[..16];

        await using var scope = _services!.CreateAsyncScope();
        var invoices = scope.ServiceProvider.GetRequiredService<SalesInvoiceService>();
        var bills = scope.ServiceProvider.GetRequiredService<PurchaseBillService>();

        // Duplicate Sales Invoice posting rejected
        var inv = await invoices.CreateInvoiceAsync(new CreateSalesInvoiceRequest(
            customerId, null, OpenDate, null, "USD", null, null, ArAccountCode, null,
            [new CreateSalesInvoiceLineRequest(productId, 1m, 50m, 0m, 0m, RevenueAccountCode)]));
        await invoices.SubmitInvoiceAsync(inv.Id);
        await invoices.PostInvoiceAsync(inv.Id, null, null);

        var dupInvPost = await Assert.ThrowsAsync<SalesDomainException>(() =>
            invoices.PostInvoiceAsync(inv.Id, null, null));
        Assert.Equal(SalesErrorKind.Conflict, dupInvPost.Kind);

        // Duplicate Purchase Bill posting rejected
        var bill = await bills.CreateBillAsync(new CreatePurchaseBillRequest(
            supplierId, supplierInvNo, OpenDate, null, "USD", ApAccountCode, null, null,
            [new CreatePurchaseBillLineInput(productId, 1m, 40m, ExpenseAccountCode)]));
        await bills.SubmitBillAsync(bill.Id);
        await bills.PostBillAsync(bill.Id, null, null);

        var dupBillPost = await Assert.ThrowsAsync<PurchasingDomainException>(() =>
            bills.PostBillAsync(bill.Id, null, null));
        Assert.Equal(PurchasingErrorKind.Conflict, dupBillPost.Kind);

        // Duplicate supplier invoice reference (case-insensitive / whitespace-trimmed) rejected
        var dupRef = await Assert.ThrowsAsync<PurchasingDomainException>(() =>
            bills.CreateBillAsync(new CreatePurchaseBillRequest(
                supplierId, $"  {supplierInvNo.ToLowerInvariant()}  ", OpenDate, null, "USD",
                ApAccountCode, null, null,
                [new CreatePurchaseBillLineInput(productId, 1m, 40m, ExpenseAccountCode)])));
        Assert.Equal(PurchasingErrorKind.Conflict, dupRef.Kind);
    }

    [PostgresFact]
    public async Task Scenario7_AtomicRollback_WhenJournalPostingFailsInClosedFiscalPeriod()
    {
        var (productId, _) = await CreateProductAndWarehouseAsync("RBACK");
        var customerId = await CreateCustomerAsync();
        var supplierId = await CreateSupplierAsync();

        Guid invId;
        Guid billId;

        await using (var scope = _services!.CreateAsyncScope())
        {
            var invoices = scope.ServiceProvider.GetRequiredService<SalesInvoiceService>();
            var bills = scope.ServiceProvider.GetRequiredService<PurchaseBillService>();

            var inv = await invoices.CreateInvoiceAsync(new CreateSalesInvoiceRequest(
                customerId, null, ClosedDate, null, "USD", null, null, ArAccountCode, null,
                [new CreateSalesInvoiceLineRequest(productId, 1m, 80m, 0m, 0m, RevenueAccountCode)]));
            await invoices.SubmitInvoiceAsync(inv.Id);
            invId = inv.Id;

            var bill = await bills.CreateBillAsync(new CreatePurchaseBillRequest(
                supplierId, $"CLS-{Guid.NewGuid():N}"[..14], ClosedDate, null, "USD",
                ApAccountCode, null, null,
                [new CreatePurchaseBillLineInput(productId, 1m, 45m, ExpenseAccountCode)]));
            await bills.SubmitBillAsync(bill.Id);
            billId = bill.Id;
        }

        await using (var scope = _services!.CreateAsyncScope())
        {
            var invoices = scope.ServiceProvider.GetRequiredService<SalesInvoiceService>();
            var bills = scope.ServiceProvider.GetRequiredService<PurchaseBillService>();

            await Assert.ThrowsAsync<AccountingDomainException>(() =>
                invoices.PostInvoiceAsync(invId, null, null));

            await Assert.ThrowsAnyAsync<Exception>(() =>
                bills.PostBillAsync(billId, null, null));
        }

        await using (var scope = _services!.CreateAsyncScope())
        {
            var salesDb = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
            var purchasingDb = scope.ServiceProvider.GetRequiredService<PurchasingDbContext>();
            var accountingDb = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();

            var savedInv = await salesDb.SalesInvoices.AsNoTracking().SingleAsync(i => i.Id == invId);
            Assert.Equal(SalesInvoiceStatus.Submitted, savedInv.Status);
            Assert.Null(savedInv.PostedJournalId);

            var savedBill = await purchasingDb.PurchaseBills.AsNoTracking().SingleAsync(b => b.Id == billId);
            Assert.Equal(PurchaseBillStatus.Submitted, savedBill.Status);
            Assert.Null(savedBill.PostedJournalId);

            Assert.False(await accountingDb.JournalEntries.AnyAsync(j =>
                j.SourceDocumentId == invId || j.SourceDocumentId == billId));
        }
    }

    [PostgresFact]
    public async Task Scenario8_TrialBalance_MaintainsDebitCreditEqualityAcrossPostedDocuments()
    {
        var (productId, _) = await CreateProductAndWarehouseAsync("TB");
        var customerId = await CreateCustomerAsync();
        var supplierId = await CreateSupplierAsync();

        await using (var scope = _services!.CreateAsyncScope())
        {
            var invoices = scope.ServiceProvider.GetRequiredService<SalesInvoiceService>();
            var bills = scope.ServiceProvider.GetRequiredService<PurchaseBillService>();

            var inv = await invoices.CreateInvoiceAsync(new CreateSalesInvoiceRequest(
                customerId, null, OpenDate, null, "USD", null, null, ArAccountCode, SalesTaxAccountCode,
                [new CreateSalesInvoiceLineRequest(productId, 3m, 100m, 0m, 10m, RevenueAccountCode)]));
            await invoices.SubmitInvoiceAsync(inv.Id);
            await invoices.PostInvoiceAsync(inv.Id, null, null);

            var bill = await bills.CreateBillAsync(new CreatePurchaseBillRequest(
                supplierId, $"TB-SUP-{Guid.NewGuid():N}"[..15], OpenDate, null, "USD",
                ApAccountCode, InputTaxAccountCode, null,
                [new CreatePurchaseBillLineInput(productId, 2m, 75m, ExpenseAccountCode, 0m, 10m)]));
            await bills.SubmitBillAsync(bill.Id);
            await bills.PostBillAsync(bill.Id, null, null);
        }

        await using (var scope = _services!.CreateAsyncScope())
        {
            var reporting = scope.ServiceProvider.GetRequiredService<FinancialReportingService>();
            var tb = await reporting.GetTrialBalanceAsync(null, null, null, false, CancellationToken.None);

            Assert.True(tb.IsBalanced);
            Assert.True(tb.TotalClosingDebit > 0m);
            Assert.Equal(tb.TotalClosingDebit, tb.TotalClosingCredit);
            Assert.Equal(tb.TotalPeriodDebit, tb.TotalPeriodCredit);
            Assert.Equal(tb.TotalOpeningDebit, tb.TotalOpeningCredit);
            Assert.NotEmpty(tb.Rows);
        }
    }

    private async Task SeedChartOfAccountsAsync(AccountService accounts)
    {
        _arAccountId = (await EnsureAccountAsync(accounts, ArAccountCode, "Accounts Receivable", "Asset", true, "AccountsReceivable")).Id;
        _inputTaxAccountId = (await EnsureAccountAsync(accounts, InputTaxAccountCode, "Input Tax Receivable", "Asset", false, null)).Id;
        _apAccountId = (await EnsureAccountAsync(accounts, ApAccountCode, "Accounts Payable", "Liability", true, "AccountsPayable")).Id;
        _salesTaxAccountId = (await EnsureAccountAsync(accounts, SalesTaxAccountCode, "Sales Tax Payable", "Liability", false, null)).Id;
        _revenueAccountId = (await EnsureAccountAsync(accounts, RevenueAccountCode, "Sales Revenue", "Revenue", false, null)).Id;
        _expenseAccountId = (await EnsureAccountAsync(accounts, ExpenseAccountCode, "Purchases Expense", "Expense", false, null)).Id;
    }

    private static async Task<AccountDto> EnsureAccountAsync(
        AccountService accounts,
        string code,
        string name,
        string type,
        bool isControl,
        string? controlType)
    {
        var existing = await accounts.GetAccountsAsync(code, null, null, 1, 10, CancellationToken.None);
        var match = existing.Items.FirstOrDefault(a => string.Equals(a.Code, code, StringComparison.OrdinalIgnoreCase));
        if (match is not null)
        {
            return match;
        }

        return await accounts.CreateAccountAsync(
            new CreateAccountRequest(code, name, null, type, null, isControl, controlType),
            CancellationToken.None);
    }

    private async Task<(Guid ProductId, Guid WarehouseId)> CreateProductAndWarehouseAsync(string prefix)
    {
        await using var scope = _services!.CreateAsyncScope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogService>();
        var inventory = scope.ServiceProvider.GetRequiredService<InventoryCatalogService>();
        var suffix = Guid.NewGuid().ToString("N")[..6];

        var category = await catalog.CreateCategoryAsync(
            new CreateCategoryRequest($"{prefix}-Cat-{suffix}", null, null), CancellationToken.None);
        var unit = await catalog.CreateUnitAsync(
            new CreateUnitOfMeasureRequest("Each", $"e{suffix}"[..7], 2), CancellationToken.None);
        var product = await catalog.CreateProductAsync(
            new CreateProductRequest($"{prefix}-{suffix}", $"{prefix} Item", null, category.Id, unit.Id), CancellationToken.None);
        var warehouseCode = $"{prefix}{suffix}";
        if (warehouseCode.Length > 10)
        {
            warehouseCode = warehouseCode[..10];
        }

        var warehouse = await inventory.CreateWarehouseAsync(
            new CreateWarehouseRequest(warehouseCode, $"{prefix} WH", null, null), CancellationToken.None);

        return (product.Id, warehouse.Id);
    }

    private async Task StockAsync(Guid productId, Guid warehouseId, decimal quantity, decimal unitCost)
    {
        await using var scope = _services!.CreateAsyncScope();
        var ops = scope.ServiceProvider.GetRequiredService<IInventoryStockOperationService>();
        await ops.RecordReceiptAsync(
            Guid.NewGuid().ToString("N"),
            new InventoryReceiptCommand(productId, warehouseId, null, quantity, unitCost, "SEED", "Seed stock", null));
    }

    private async Task<Guid> CreateCustomerAsync()
    {
        await using var scope = _services!.CreateAsyncScope();
        var customers = scope.ServiceProvider.GetRequiredService<CustomerService>();
        var customer = await customers.CreateCustomerAsync(
            new CreateCustomerRequest($"C-{Guid.NewGuid():N}"[..12], "E2E Customer", null, null, null, null, null, 30, null));
        return customer.Id;
    }

    private async Task<Guid> CreateSupplierAsync()
    {
        await using var scope = _services!.CreateAsyncScope();
        var suppliers = scope.ServiceProvider.GetRequiredService<SupplierService>();
        var supplier = await suppliers.CreateSupplierAsync(
            new CreateSupplierRequest($"S-{Guid.NewGuid():N}"[..12], "E2E Supplier", null, null, null, null, null));
        return supplier.Id;
    }

    private async Task<SalesOrderDetailDto> CreateConfirmedSalesOrderAsync(
        params (Guid ProductId, decimal Quantity, decimal UnitPrice, decimal TaxRatePercent)[] lines)
    {
        var customerId = await CreateCustomerAsync();
        await using var scope = _services!.CreateAsyncScope();
        var orders = scope.ServiceProvider.GetRequiredService<SalesOrderService>();
        var created = await orders.CreateSalesOrderAsync(new CreateSalesOrderRequest(
            customerId, OpenDate, null, "USD", null,
            lines.Select(l => new SalesDocumentLineRequest(l.ProductId, l.Quantity, l.UnitPrice, l.TaxRatePercent, null)).ToList()));
        return await orders.ConfirmSalesOrderAsync(created.Id);
    }

    private async Task<PurchaseOrderDto> CreateSubmittedPurchaseOrderAsync(Guid productId, decimal quantity, decimal unitPrice)
    {
        var supplierId = await CreateSupplierAsync();
        await using var scope = _services!.CreateAsyncScope();
        var orders = scope.ServiceProvider.GetRequiredService<PurchaseOrderService>();
        var created = await orders.CreateOrderAsync(new CreatePurchaseOrderRequest(
            supplierId, OpenDate, null, "USD", null, null,
            [new PurchaseOrderLineInput(productId, quantity, unitPrice)]));
        return await orders.SubmitOrderAsync(created.Id);
    }

    private async Task DeliverAsync(Guid orderId, RecordDeliveryRequest request)
    {
        await using var scope = _services!.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SalesOrderService>().RecordDeliveryAsync(orderId, request);
    }

    private async Task<GoodsReceiptDto> ReceiveAsync(Guid orderId, ReceivePurchaseOrderRequest request)
    {
        await using var scope = _services!.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GoodsReceiptService>().ReceiveAsync(orderId, request);
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "OpenFlowErp.Tests.Integration";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
