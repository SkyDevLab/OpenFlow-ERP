using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OpenFlowErp.Core.AI;
using OpenFlowErp.Modules.Assistant;
using OpenFlowErp.Modules.Assistant.Application;

namespace OpenFlowErp.Tests.Unit;

public sealed class AssistantEngineTests
{
    private static readonly DateOnly FixedToday = new(2026, 6, 15);

    [Fact]
    public void ModuleDiscovery_IncludesEnabledExcludesDisabled_AndHandlesMissingHandlers()
    {
        var enabledProvider = new StubMetadataProvider(CreateInventoryMetadata(isEnabled: true));
        var disabledProvider = new StubMetadataProvider(CreateSalesMetadata(isEnabled: false));
        var inventoryHandler = new StubQueryHandler("inventory", "stock_summary", "low_stock");

        var registry = new ModuleKnowledgeRegistry(
            [enabledProvider, disabledProvider],
            [inventoryHandler]);

        var enabledModules = registry.GetEnabledModules();

        Assert.Single(enabledModules);
        Assert.Equal("inventory", enabledModules[0].ModuleId);

        Assert.NotNull(registry.GetHandler("inventory", "stock_summary"));
        Assert.Null(registry.GetHandler("inventory", "non_existent_intent"));
        Assert.Null(registry.GetHandler("unknown_module", "stock_summary"));
        Assert.Null(registry.GetHandler("sales", "sales_summary"));
    }

    [Theory]
    [InlineData("Show me low stock items", "inventory", "low_stock")]
    [InlineData("Which products are below reorder level?", "inventory", "low_stock")]
    [InlineData("What is our inventroy stock summary?", "inventory", "stock_summary")]
    [InlineData("Show outstanding recievables", "sales", "receivables_summary")]
    [InlineData("What is our unpaid AR balance?", "sales", "receivables_summary")]
    [InlineData("Show total sales revenue", "sales", "sales_summary")]
    public async Task RuleBasedProvider_UnderstandsMultipleWordingsSynonymsAndMisspellings(
        string question,
        string expectedModule,
        string expectedIntent)
    {
        var provider = new RuleBasedQueryProvider();
        var context = CreateContext();

        var result = await provider.UnderstandAsync(question, context);

        Assert.True(result.IsUnderstood, $"Expected '{question}' to be understood.");
        Assert.NotNull(result.Plan);
        Assert.Equal(expectedModule, result.Plan!.Module);
        Assert.Equal(expectedIntent, result.Plan.Intent);
        Assert.Equal("RuleBased", result.ProviderName);
    }

    [Theory]
    [InlineData("Show sales summary for last month", "last_month", 2026, 5, 1, 2026, 5, 31)]
    [InlineData("Show sales summary for this quarter", "this_quarter", 2026, 4, 1, 2026, 6, 15)]
    [InlineData("Show sales summary for last 90 days", "last_90_days", 2026, 3, 18, 2026, 6, 15)]
    public async Task RuleBasedProvider_ExtractsDateRangesAndPeriods(
        string question,
        string expectedPeriod,
        int fromYear,
        int fromMonth,
        int fromDay,
        int toYear,
        int toMonth,
        int toDay)
    {
        var provider = new RuleBasedQueryProvider();
        var context = CreateContext();

        var result = await provider.UnderstandAsync(question, context);

        Assert.True(result.IsUnderstood);
        Assert.NotNull(result.Plan);
        Assert.Equal(expectedPeriod, result.Plan!.Period);
        Assert.Equal(new DateOnly(fromYear, fromMonth, fromDay), result.Plan.FromDate);
        Assert.Equal(new DateOnly(toYear, toMonth, toDay), result.Plan.ToDate);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("hello there")]
    public async Task RuleBasedProvider_MissingOrAmbiguousQuestions_ReturnsNotUnderstood(string question)
    {
        var provider = new RuleBasedQueryProvider();
        var context = CreateContext();

        var result = await provider.UnderstandAsync(question, context);

        Assert.False(result.IsUnderstood);
        Assert.Null(result.Plan);
        Assert.False(string.IsNullOrWhiteSpace(result.ClarificationMessage));
    }

    [Theory]
    [InlineData("Show employee payroll for this month", true)]
    [InlineData("What is the weather in Seattle today?", false)]
    public async Task RuleBasedProvider_UnsupportedNonErpQuestions_ReturnsNotUnderstood(
        string question,
        bool expectUnsupportedReason)
    {
        var provider = new RuleBasedQueryProvider();
        var context = CreateContext();

        var result = await provider.UnderstandAsync(question, context);

        Assert.False(result.IsUnderstood);
        Assert.Null(result.Plan);
        if (expectUnsupportedReason)
        {
            Assert.False(string.IsNullOrWhiteSpace(result.UnsupportedReason));
        }
        else
        {
            Assert.False(string.IsNullOrWhiteSpace(result.UnsupportedReason ?? result.ClarificationMessage));
        }
    }

    [Fact]
    public void QueryPlanValidator_RejectsDisabledOrUnknownModules()
    {
        var validator = CreateValidator();
        var context = CreateContext(includeSales: false);

        var disabledPlan = new QueryPlan("sales", "sales_summary", []);
        var disabledResult = validator.Validate(disabledPlan, context);
        Assert.False(disabledResult.IsValid);

        var unknownPlan = new QueryPlan("payroll", "run_payroll", []);
        var unknownResult = validator.Validate(unknownPlan, context);
        Assert.False(unknownResult.IsValid);
    }

    [Fact]
    public void QueryPlanValidator_RejectsInvalidFilterFieldAndInvalidGroupBy()
    {
        var validator = CreateValidator();
        var context = CreateContext();

        var badFilterPlan = new QueryPlan(
            "inventory",
            "stock_summary",
            [new QueryFilter("password_hash", "eq", "abc")]);

        var badFilterResult = validator.Validate(badFilterPlan, context);
        Assert.False(badFilterResult.IsValid);
        Assert.Contains("not allowed", badFilterResult.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        var badGroupByPlan = new QueryPlan(
            "inventory",
            "stock_summary",
            [],
            GroupBy: "secret_column");

        var badGroupByResult = validator.Validate(badGroupByPlan, context);
        Assert.False(badGroupByResult.IsValid);
        Assert.Contains("GroupBy", badGroupByResult.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("; DROP TABLE inventory.stock_balances")]
    [InlineData("SELECT * FROM identity.users")]
    public void QueryPlanValidator_RejectsSqlInjectionAttempts(string maliciousValue)
    {
        var validator = CreateValidator();
        var context = CreateContext();

        var plan = new QueryPlan(
            "inventory",
            "stock_summary",
            [new QueryFilter("warehouse", "eq", maliciousValue)]);

        var result = validator.Validate(plan, context);

        Assert.False(result.IsValid);
        Assert.Contains("unsafe", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void QueryPlanValidator_ClampsExcessiveLimitToMaxRows()
    {
        var validator = CreateValidator();
        var context = CreateContext(maxRows: 25);

        var plan = new QueryPlan("inventory", "stock_summary", [], Limit: 5000);
        var result = validator.Validate(plan, context);

        Assert.True(result.IsValid);
        Assert.NotNull(result.SanitizedPlan);
        Assert.Equal(25, result.SanitizedPlan!.Limit);
    }

    [Fact]
    public async Task LocalNlpQueryProvider_ValidCompactJsonResponse_ReturnsParsedQueryPlan()
    {
        const string ollamaJson = """
            {
              "message": {
                "content": "{\"module\":\"inventory\",\"intent\":\"low_stock\",\"filters\":[{\"field\":\"warehouse\",\"operator\":\"eq\",\"value\":\"MAIN\"}],\"groupBy\":\"warehouse\",\"limit\":10}"
              }
            }
            """;

        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(ollamaJson, Encoding.UTF8, "application/json")
        });

        var provider = CreateLocalNlpProvider(handler);
        var result = await provider.UnderstandAsync("Low stock in main warehouse", CreateContext());

        Assert.True(result.IsUnderstood);
        Assert.NotNull(result.Plan);
        Assert.Equal("inventory", result.Plan!.Module);
        Assert.Equal("low_stock", result.Plan.Intent);
        Assert.Single(result.Plan.Filters);
        Assert.Equal("warehouse", result.Plan.Filters[0].Field);
        Assert.Equal("MAIN", result.Plan.Filters[0].Value);
        Assert.Equal(10, result.Plan.Limit);
    }

    [Fact]
    public async Task LocalNlpQueryProvider_InvalidJsonResponse_FailsGracefully()
    {
        const string invalidOllamaJson = """
            {
              "message": {
                "content": "{ not valid json !!!"
              }
            }
            """;

        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(invalidOllamaJson, Encoding.UTF8, "application/json")
        });

        var provider = CreateLocalNlpProvider(handler);
        var result = await provider.UnderstandAsync("Low stock in main warehouse", CreateContext());

        Assert.False(result.IsUnderstood);
        Assert.Null(result.Plan);
        Assert.False(string.IsNullOrWhiteSpace(result.ClarificationMessage));
    }

    [Fact]
    public async Task LocalNlpQueryProvider_HttpRequestException_FailsGracefully()
    {
        var handler = new StubHttpMessageHandler(_ => throw new HttpRequestException("Connection refused"));

        var provider = CreateLocalNlpProvider(handler);
        var result = await provider.UnderstandAsync("Low stock in main warehouse", CreateContext());

        Assert.False(result.IsUnderstood);
        Assert.Null(result.Plan);
        Assert.Contains("unreachable", result.ClarificationMessage, StringComparison.OrdinalIgnoreCase);
    }

    private static LocalNlpQueryProvider CreateLocalNlpProvider(HttpMessageHandler httpHandler)
    {
        var httpClient = new HttpClient(httpHandler);
        var options = Options.Create(new AssistantOptions
        {
            Enabled = true,
            LocalNlpEndpoint = "http://localhost:11434/api/chat",
            LocalNlpFormat = "Ollama",
            ModelName = "qwen3:0.6b",
            RequestTimeoutSeconds = 5
        });

        var registry = new ModuleKnowledgeRegistry(
            [new StubMetadataProvider(CreateInventoryMetadata(true)), new StubMetadataProvider(CreateSalesMetadata(true))],
            [new StubQueryHandler("inventory", "stock_summary", "low_stock"), new StubQueryHandler("sales", "sales_summary", "receivables_summary")]);

        return new LocalNlpQueryProvider(httpClient, options, registry, NullLogger<LocalNlpQueryProvider>.Instance);
    }

    private static QueryPlanValidator CreateValidator()
    {
        var registry = new ModuleKnowledgeRegistry(
            [new StubMetadataProvider(CreateInventoryMetadata(true)), new StubMetadataProvider(CreateSalesMetadata(true))],
            [new StubQueryHandler("inventory", "stock_summary", "low_stock"), new StubQueryHandler("sales", "sales_summary", "receivables_summary")]);

        return new QueryPlanValidator(registry);
    }

    private static AssistantContext CreateContext(bool includeSales = true, int maxRows = 25)
    {
        var modules = new List<ModuleMetadata> { CreateInventoryMetadata(true) };
        if (includeSales)
        {
            modules.Add(CreateSalesMetadata(true));
        }

        return new AssistantContext(
            UserId: Guid.NewGuid(),
            UserEmail: "tester@openerp.local",
            UserPermissions: ["assistant.query", "inventory.stock.read", "sales.invoices.read"],
            EnabledModules: modules,
            TodayUtc: FixedToday,
            CurrencyCode: "USD",
            MaxRows: maxRows);
    }

    private static ModuleMetadata CreateInventoryMetadata(bool isEnabled) =>
        new(
            ModuleId: "inventory",
            ModuleName: "Inventory",
            IsEnabled: isEnabled,
            Description: "Warehouses, stock balances, and valuation.",
            BusinessTerms: ["inventory", "stock", "warehouse", "reorder", "low stock"],
            Entities:
            [
                new EntityMetadata("StockBalance", "On-hand stock", ["ProductId", "WarehouseId", "QuantityOnHand", "TotalValue"], [])
            ],
            SupportedIntents:
            [
                new SupportedIntentMetadata(
                    IntentId: "stock_summary",
                    Description: "Total stock quantity and valuation",
                    RequiredPermission: "inventory.stock.read",
                    Synonyms: ["stock summary", "inventory summary", "total stock", "stock valuation"],
                    ExampleQuestions: ["What is our total stock summary?"],
                    AllowedFilters: ["warehouse", "category", "sku"],
                    AllowedGroupByFields: ["warehouse", "category"]),
                new SupportedIntentMetadata(
                    IntentId: "low_stock",
                    Description: "Products below reorder level",
                    RequiredPermission: "inventory.stock.read",
                    Synonyms: ["low stock", "reorder level", "below reorder", "out of stock"],
                    ExampleQuestions: ["Show me low stock items"],
                    AllowedFilters: ["warehouse", "category"],
                    AllowedGroupByFields: ["warehouse", "category"])
            ],
            BusinessRules: ["Moving Average Cost valuation."]);

    private static ModuleMetadata CreateSalesMetadata(bool isEnabled) =>
        new(
            ModuleId: "sales",
            ModuleName: "Sales",
            IsEnabled: isEnabled,
            Description: "Customers, sales orders, invoices, and receivables.",
            BusinessTerms: ["sales", "revenue", "invoices", "receivables", "ar"],
            Entities:
            [
                new EntityMetadata("SalesInvoice", "Customer invoices", ["InvoiceNumber", "TotalAmount", "BalanceDue", "Status"], [])
            ],
            SupportedIntents:
            [
                new SupportedIntentMetadata(
                    IntentId: "sales_summary",
                    Description: "Total invoiced sales revenue",
                    RequiredPermission: "sales.invoices.read",
                    Synonyms: ["sales summary", "total sales", "sales revenue", "invoiced sales"],
                    ExampleQuestions: ["Show total sales revenue"],
                    AllowedFilters: ["customer", "status"],
                    AllowedGroupByFields: ["customer", "status", "month"]),
                new SupportedIntentMetadata(
                    IntentId: "receivables_summary",
                    Description: "Outstanding and overdue receivables",
                    RequiredPermission: "sales.invoices.read",
                    Synonyms: ["receivables", "outstanding ar", "unpaid ar", "accounts receivable"],
                    ExampleQuestions: ["Show outstanding receivables"],
                    AllowedFilters: ["customer", "overdueOnly"],
                    AllowedGroupByFields: ["customer"])
            ],
            BusinessRules: ["Posted invoices drive AR."]);

    private sealed class StubMetadataProvider(ModuleMetadata metadata) : IAiModuleMetadataProvider
    {
        public ModuleMetadata GetMetadata() => metadata;
    }

    private sealed class StubQueryHandler(string moduleId, params string[] intents) : IModuleQueryHandler
    {
        private readonly HashSet<string> _intents = new(intents, StringComparer.OrdinalIgnoreCase);

        public string ModuleId { get; } = moduleId;

        public bool CanHandle(string intent) => _intents.Contains(intent);

        public Task<AiResponseData> ExecuteAsync(
            QueryPlan plan,
            AssistantContext context,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new AiResponseData(AiResponseType.Text, "OK"));
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(handler(request));
    }
}
