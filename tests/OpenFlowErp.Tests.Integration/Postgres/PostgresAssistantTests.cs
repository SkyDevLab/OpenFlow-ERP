using System.Security.Claims;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using OpenFlowErp.Core.AI;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Accounting;
using OpenFlowErp.Modules.Accounting.Application;
using OpenFlowErp.Modules.Accounting.Contracts;
using OpenFlowErp.Modules.Assistant;
using OpenFlowErp.Modules.Assistant.Application;
using OpenFlowErp.Modules.Catalog;
using OpenFlowErp.Modules.Catalog.Application;
using OpenFlowErp.Modules.Identity;
using OpenFlowErp.Modules.Inventory;
using OpenFlowErp.Modules.Inventory.Application;
using OpenFlowErp.Modules.Inventory.Contracts;
using OpenFlowErp.Modules.Organization;
using OpenFlowErp.Modules.Organization.Application;
using OpenFlowErp.Modules.Purchasing;
using OpenFlowErp.Modules.Purchasing.Application;
using OpenFlowErp.Modules.Sales;
using OpenFlowErp.Modules.Sales.Application;

namespace OpenFlowErp.Tests.Integration.Postgres;

public sealed class PostgresAssistantTests : IClassFixture<PostgresDatabaseFixture>, IAsyncLifetime
{
    private const string CashAccountCode = "1000";
    private const string ArAccountCode = "1100";
    private const string ApAccountCode = "2100";
    private const string RevenueAccountCode = "4100";
    private const string ExpenseAccountCode = "5100";

    private static readonly DateOnly TodayUtc = DateOnly.FromDateTime(DateTime.UtcNow);

    private readonly PostgresDatabaseFixture _database;
    private ServiceProvider? _services;

    private Guid _cashAccountId;
    private Guid _revenueAccountId;

    public PostgresAssistantTests(PostgresDatabaseFixture database) => _database = database;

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
        services.AddModule<AssistantModule>(configuration);
        services.AddScoped<IPermissionChecker, ClaimBasedPermissionChecker>();
        _services = services.BuildServiceProvider();

        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ModuleDatabaseMigrator>().MigrateAsync();

        await scope.ServiceProvider.GetRequiredService<OrganizationCompanyService>().UpsertSettingsAsync(
            new UpsertCompanySettingsRequest("USD", 1, "UTC", "yyyy-MM-dd", true, true));

        var fiscal = scope.ServiceProvider.GetRequiredService<FiscalCalendarService>();
        var existingYears = await fiscal.GetFiscalYearsAsync();
        if (existingYears.All(y => y.Name != "FY2028"))
        {
            await fiscal.CreateFiscalYearAsync(new CreateFiscalYearRequest("FY2028", new DateOnly(2028, 1, 1)));
        }

        var currentYearName = $"FY{TodayUtc.Year}";
        if (TodayUtc.Year != 2028 && existingYears.All(y => y.Name != currentYearName))
        {
            await fiscal.CreateFiscalYearAsync(new CreateFiscalYearRequest(currentYearName, new DateOnly(TodayUtc.Year, 1, 1)));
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
    public async Task Assistant_QueriesSalesPurchasingAccountingCatalogOrganization_AgainstPostgres17()
    {
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

        // 1. Seed catalog category, unit, product, and warehouse + opening stock
        Guid productId;
        Guid warehouseId;
        await using (var scope = _services!.CreateAsyncScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogService>();
            var inventory = scope.ServiceProvider.GetRequiredService<InventoryCatalogService>();
            var stockOps = scope.ServiceProvider.GetRequiredService<IInventoryStockOperationService>();

            var category = await catalog.CreateCategoryAsync(
                new CreateCategoryRequest($"AI-Cat-{suffix}", "AI test category", null), CancellationToken.None);
            var unit = await catalog.CreateUnitAsync(
                new CreateUnitOfMeasureRequest($"Each-{suffix}", $"E{suffix}"[..7], 2), CancellationToken.None);
            var product = await catalog.CreateProductAsync(
                new CreateProductRequest($"AI-{suffix}", $"AI Widget {suffix}", "Postgres AI test product", category.Id, unit.Id),
                CancellationToken.None);
            var warehouse = await inventory.CreateWarehouseAsync(
                new CreateWarehouseRequest($"WH{suffix}"[..8], $"AI WH {suffix}", null, null),
                CancellationToken.None);

            await stockOps.RecordReceiptAsync(
                Guid.NewGuid().ToString("N"),
                new InventoryReceiptCommand(product.Id, warehouse.Id, null, 20m, 10m, "SEED", "Opening stock", null));

            productId = product.Id;
            warehouseId = warehouse.Id;
        }

        // 2. Seed submitted Purchase Order and posted Purchase Bill
        Guid submittedPoId;
        Guid postedBillId;
        await using (var scope = _services!.CreateAsyncScope())
        {
            var suppliers = scope.ServiceProvider.GetRequiredService<SupplierService>();
            var poService = scope.ServiceProvider.GetRequiredService<PurchaseOrderService>();
            var billService = scope.ServiceProvider.GetRequiredService<PurchaseBillService>();

            var supplier = await suppliers.CreateSupplierAsync(
                new CreateSupplierRequest($"SUP-{suffix}", $"AI Supplier {suffix}", null, null, null, null, null));

            var po = await poService.CreateOrderAsync(new CreatePurchaseOrderRequest(
                supplier.Id, TodayUtc, TodayUtc.AddDays(7), "USD", null, null,
                [new PurchaseOrderLineInput(productId, 5m, 20m)]));
            var submittedPo = await poService.SubmitOrderAsync(po.Id);
            submittedPoId = submittedPo.Id;

            var bill = await billService.CreateBillAsync(new CreatePurchaseBillRequest(
                supplier.Id,
                $"BILL-{suffix}",
                TodayUtc,
                TodayUtc.AddDays(30),
                "USD",
                ApAccountCode,
                null,
                "AI test bill",
                [new CreatePurchaseBillLineInput(productId, 2m, 30m, ExpenseAccountCode, 0m, 0m)]));
            await billService.SubmitBillAsync(bill.Id);
            var postedBill = await billService.PostBillAsync(bill.Id, $"post-bill-{bill.Id}", null);
            postedBillId = postedBill.Id;
        }

        // 3. Seed confirmed Sales Order, delivery, and posted Sales Invoice
        Guid postedInvoiceId;
        await using (var scope = _services!.CreateAsyncScope())
        {
            var customers = scope.ServiceProvider.GetRequiredService<CustomerService>();
            var soService = scope.ServiceProvider.GetRequiredService<SalesOrderService>();
            var invoiceService = scope.ServiceProvider.GetRequiredService<SalesInvoiceService>();

            var customer = await customers.CreateCustomerAsync(
                new CreateCustomerRequest($"CUS-{suffix}", $"AI Customer {suffix}", null, null, null, null, null, 30, null));

            var createdOrder = await soService.CreateSalesOrderAsync(new CreateSalesOrderRequest(
                customer.Id, TodayUtc, TodayUtc.AddDays(5), "USD", null,
                [new SalesDocumentLineRequest(productId, 4m, 25m, 0m, null)]));
            var confirmedOrder = await soService.ConfirmSalesOrderAsync(createdOrder.Id);
            var orderLineId = confirmedOrder.Lines.Single().Id;

            await soService.RecordDeliveryAsync(confirmedOrder.Id, new RecordDeliveryRequest(
                warehouseId, null, null, null, $"dlv-{Guid.NewGuid():N}",
                [new RecordDeliveryLineRequest(orderLineId, 4m)]));

            var createdInvoice = await invoiceService.CreateInvoiceFromOrderAsync(
                confirmedOrder.Id,
                new CreateSalesInvoiceFromOrderRequest(
                    TodayUtc, null, null, "AI Sales Invoice", null, null,
                    [new CreateSalesInvoiceFromOrderLineRequest(orderLineId, 4m, 0m, RevenueAccountCode)]));
            await invoiceService.SubmitInvoiceAsync(createdInvoice.Id);
            var postedInvoice = await invoiceService.PostInvoiceAsync(createdInvoice.Id, $"post-inv-{createdInvoice.Id}", null);
            postedInvoiceId = postedInvoice.Id;
        }

        // 4. Seed posted Cash journal entry
        await using (var scope = _services!.CreateAsyncScope())
        {
            var journals = scope.ServiceProvider.GetRequiredService<JournalService>();
            var cashJournal = await journals.CreateJournalAsync(
                new SaveJournalRequest(
                    TodayUtc,
                    "Initial cash deposit",
                    $"CASH-{suffix}",
                    [
                        new JournalLineRequest(_cashAccountId, "Cash deposit", 500m, 0m),
                        new JournalLineRequest(_revenueAccountId, "Cash revenue", 0m, 500m)
                    ]),
                CancellationToken.None);
            await journals.SubmitAsync(cashJournal.Id, CancellationToken.None);
            await journals.PostAsync(cashJournal.Id, CancellationToken.None);
        }

        // 5. Query AssistantOrchestrator in Lite mode across all seeded modules
        await using (var scope = _services!.CreateAsyncScope())
        {
            var orchestrator = scope.ServiceProvider.GetRequiredService<AssistantOrchestrator>();
            var catalog = scope.ServiceProvider.GetRequiredService<PermissionCatalog>();
            var adminUser = CreateAdminPrincipal(catalog);

            // Sales: sales_summary
            var salesSummary = await orchestrator.AskAsync("Show sales summary this month", "Lite", adminUser);
            Assert.True(salesSummary.Success);
            Assert.Equal("sales", salesSummary.ModuleId);
            Assert.Equal("sales_summary", salesSummary.IntentId);
            Assert.Equal("RuleBased", salesSummary.Provider);
            Assert.NotNull(salesSummary.Data.Metric);
            Assert.Contains("100.00", salesSummary.Data.Summary, StringComparison.Ordinal);

            // Sales: outstanding_receivables
            var receivables = await orchestrator.AskAsync("Show unpaid customer invoices", "Lite", adminUser);
            Assert.True(receivables.Success);
            Assert.Equal("sales", receivables.ModuleId);
            Assert.Equal("outstanding_receivables", receivables.IntentId);
            Assert.NotNull(receivables.Data.Table);
            Assert.NotNull(receivables.Data.Table!.RowLinks);
            Assert.Contains($"/sales/invoices/{postedInvoiceId}", receivables.Data.Table.RowLinks!);

            // Purchasing: pending_purchase_orders
            var pendingPos = await orchestrator.AskAsync("Show open purchase orders", "Lite", adminUser);
            Assert.True(pendingPos.Success);
            Assert.Equal("purchasing", pendingPos.ModuleId);
            Assert.Equal("pending_purchase_orders", pendingPos.IntentId);
            Assert.NotNull(pendingPos.Data.Table);
            Assert.NotNull(pendingPos.Data.Table!.RowLinks);
            Assert.Contains($"/purchasing/orders/{submittedPoId}", pendingPos.Data.Table.RowLinks!);

            // Purchasing: outstanding_payables
            var payables = await orchestrator.AskAsync("Show unpaid supplier bills", "Lite", adminUser);
            Assert.True(payables.Success);
            Assert.Equal("purchasing", payables.ModuleId);
            Assert.Equal("outstanding_payables", payables.IntentId);
            Assert.NotNull(payables.Data.Table);
            Assert.NotNull(payables.Data.Table!.RowLinks);
            Assert.Contains($"/purchasing/bills/{postedBillId}", payables.Data.Table.RowLinks!);

            // Accounting: trial_balance_check
            var trialBalance = await orchestrator.AskAsync("Run a trial balance check", "Lite", adminUser);
            Assert.True(trialBalance.Success);
            Assert.Equal("accounting", trialBalance.ModuleId);
            Assert.Equal("trial_balance_check", trialBalance.IntentId);
            Assert.Equal("/accounting/reports/trial-balance", trialBalance.Data.ActionUrl);
            Assert.Equal("Balanced", trialBalance.Data.Metric?.Value);

            // Accounting: cash_balance
            var cashBalance = await orchestrator.AskAsync("What is our current cash balance?", "Lite", adminUser);
            Assert.True(cashBalance.Success);
            Assert.Equal("accounting", cashBalance.ModuleId);
            Assert.Equal("cash_balance", cashBalance.IntentId);
            Assert.Contains("500.00", cashBalance.Data.Summary, StringComparison.Ordinal);

            // Catalog: catalog_product_lookup
            var productLookup = await orchestrator.AskAsync("Show active products in the catalog", "Lite", adminUser);
            Assert.True(productLookup.Success);
            Assert.Equal("catalog", productLookup.ModuleId);
            Assert.Equal("catalog_product_lookup", productLookup.IntentId);
            Assert.NotNull(productLookup.Data.Table);
            Assert.NotNull(productLookup.Data.Table!.RowLinks);
            Assert.Contains($"/catalog/products/{productId}", productLookup.Data.Table.RowLinks!);

            // Organization: organization_fiscal_status
            var fiscalStatus = await orchestrator.AskAsync("What is our current fiscal calendar status?", "Lite", adminUser);
            Assert.True(fiscalStatus.Success);
            Assert.Equal("organization", fiscalStatus.ModuleId);
            Assert.Equal("organization_fiscal_status", fiscalStatus.IntentId);
            Assert.Equal("/organization/fiscal-calendar", fiscalStatus.Data.ActionUrl);
            Assert.NotNull(fiscalStatus.Data.Table);
            Assert.Contains(fiscalStatus.Data.Table!.Rows, row => row.Contains("FY2028", StringComparer.OrdinalIgnoreCase));
        }
    }

    [PostgresFact]
    public async Task Assistant_GetCapabilities_ReturnsAllEnabledPostgresModules()
    {
        await using var scope = _services!.CreateAsyncScope();
        var orchestrator = scope.ServiceProvider.GetRequiredService<AssistantOrchestrator>();
        var catalog = scope.ServiceProvider.GetRequiredService<PermissionCatalog>();
        var adminUser = CreateAdminPrincipal(catalog);

        var capabilities = await orchestrator.GetCapabilitiesAsync(adminUser);

        Assert.True(capabilities.Enabled);
        var moduleIds = capabilities.Modules.Select(m => m.ModuleId).ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Contains("inventory", moduleIds);
        Assert.Contains("sales", moduleIds);
        Assert.Contains("purchasing", moduleIds);
        Assert.Contains("accounting", moduleIds);
        Assert.Contains("catalog", moduleIds);
        Assert.Contains("organization", moduleIds);
    }

    private async Task SeedChartOfAccountsAsync(AccountService accounts)
    {
        _cashAccountId = (await EnsureAccountAsync(accounts, CashAccountCode, "Cash on Hand", "Asset", false, null)).Id;
        await EnsureAccountAsync(accounts, ArAccountCode, "Accounts Receivable", "Asset", true, "AccountsReceivable");
        await EnsureAccountAsync(accounts, ApAccountCode, "Accounts Payable", "Liability", true, "AccountsPayable");
        _revenueAccountId = (await EnsureAccountAsync(accounts, RevenueAccountCode, "Sales Revenue", "Revenue", false, null)).Id;
        await EnsureAccountAsync(accounts, ExpenseAccountCode, "Purchases Expense", "Expense", false, null);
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

    private static ClaimsPrincipal CreateAdminPrincipal(PermissionCatalog catalog)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
            new(ClaimTypes.Email, "admin@openflow.local")
        };

        foreach (var permission in catalog.Permissions)
        {
            claims.Add(new Claim("permission", permission.Code));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
    }

    private sealed class ClaimBasedPermissionChecker : IPermissionChecker
    {
        public Task<bool> HasPermissionAsync(
            ClaimsPrincipal user,
            string permissionCode,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(user.HasClaim("permission", permissionCode));
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "OpenFlowErp.Tests.Integration";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
