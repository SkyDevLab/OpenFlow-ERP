using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using OpenFlowErp.Core.AI;
using OpenFlowErp.Modules.Assistant;
using OpenFlowErp.Modules.Assistant.Application;
using OpenFlowErp.Modules.Assistant.Endpoints;
using OpenFlowErp.Modules.Catalog;
using OpenFlowErp.Modules.Catalog.Application;
using OpenFlowErp.Modules.Identity.Application;
using OpenFlowErp.Modules.Inventory;
using OpenFlowErp.Modules.Inventory.Application;
using OpenFlowErp.Modules.Sales;

namespace OpenFlowErp.Tests.Integration;

public sealed class AssistantIntegrationTests : IClassFixture<ApiWebApplicationFactory>
{
    private readonly ApiWebApplicationFactory _factory;

    public AssistantIntegrationTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AskAssistant_WithSeededInventoryData_ReturnsLiveGroundedResponse()
    {
        using var adminClient = await _factory.CreateAuthenticatedClientAsync();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var unitResp = await adminClient.PostAsJsonAsync("/api/catalog/units",
            new CreateUnitOfMeasureRequest($"EA-{suffix}", $"Each {suffix}", 2));
        unitResp.EnsureSuccessStatusCode();
        var unit = await unitResp.Content.ReadFromJsonAsync<UnitOfMeasureDto>();

        var catResp = await adminClient.PostAsJsonAsync("/api/catalog/categories",
            new CreateCategoryRequest($"Cat-{suffix}", "Assistant test category", null));
        catResp.EnsureSuccessStatusCode();
        var category = await catResp.Content.ReadFromJsonAsync<CategoryDto>();

        var prodResp = await adminClient.PostAsJsonAsync("/api/catalog/products",
            new CreateProductRequest(
                $"SKU-{suffix}",
                $"Assistant Widget {suffix}",
                "Seeded for assistant integration test",
                category!.Id,
                unit!.Id));
        prodResp.EnsureSuccessStatusCode();
        var product = await prodResp.Content.ReadFromJsonAsync<ProductDto>();

        var whResp = await adminClient.PostAsJsonAsync("/api/inventory/warehouses",
            new CreateWarehouseRequest($"WH-{suffix}", $"Main WH {suffix}", null, null));
        whResp.EnsureSuccessStatusCode();
        var warehouse = await whResp.Content.ReadFromJsonAsync<WarehouseDto>();

        using var openStockReq = new HttpRequestMessage(HttpMethod.Post, "/api/inventory/opening-stock")
        {
            Content = JsonContent.Create(new StockChangeRequest(
                product!.Id,
                warehouse!.Id,
                null,
                5m,
                $"OPEN-{suffix}",
                "Initial seeded stock",
                null,
                12.50m))
        };
        openStockReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        var stockResp = await adminClient.SendAsync(openStockReq);
        stockResp.EnsureSuccessStatusCode();

        var queryResp = await adminClient.PostAsJsonAsync(
            "/api/assistant/query",
            new AskAssistantRequest("What is the current stock value?", Mode: "Lite"));

        Assert.Equal(HttpStatusCode.OK, queryResp.StatusCode);
        var aiResponse = await queryResp.Content.ReadFromJsonAsync<AiResponse>();
        Assert.NotNull(aiResponse);
        Assert.True(aiResponse!.Success);
        Assert.Equal("inventory", aiResponse.ModuleId);
        Assert.Equal("inventory_stock_value", aiResponse.IntentId);
        Assert.Equal("RuleBased", aiResponse.Provider);
        Assert.False(string.IsNullOrWhiteSpace(aiResponse.Data.Summary));
    }

    [Fact]
    public async Task AskAssistant_EnforcesAssistantQueryAndModulePermissions()
    {
        using var adminClient = await _factory.CreateAuthenticatedClientAsync();

        // 1. User without assistant.query gets 403 Forbidden
        var (noAssistantEmail, noAssistantPass) = await CreateUserWithPermissionsAsync(
            adminClient,
            [InventoryPermissions.StockRead]);
        using var noAssistantClient = await _factory.CreateAuthenticatedClientAsync(noAssistantEmail, noAssistantPass);

        var forbiddenQueryResp = await noAssistantClient.PostAsJsonAsync(
            "/api/assistant/query",
            new AskAssistantRequest("Show stock summary", Mode: "Lite"));
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenQueryResp.StatusCode);

        var forbiddenCapResp = await noAssistantClient.GetAsync("/api/assistant/capabilities");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenCapResp.StatusCode);

        // 2. User with assistant.query + inventory.stock.read, WITHOUT sales.invoices.read, cannot query sales_summary
        var (invOnlyEmail, invOnlyPass) = await CreateUserWithPermissionsAsync(
            adminClient,
            [AssistantPermissions.Query, InventoryPermissions.StockRead]);
        using var invOnlyClient = await _factory.CreateAuthenticatedClientAsync(invOnlyEmail, invOnlyPass);

        var capResp = await invOnlyClient.GetAsync("/api/assistant/capabilities");
        capResp.EnsureSuccessStatusCode();
        var capabilities = await capResp.Content.ReadFromJsonAsync<AssistantCapabilitiesResponse>();
        Assert.NotNull(capabilities);
        Assert.DoesNotContain(
            capabilities!.Modules.SelectMany(m => m.SupportedIntents),
            i => string.Equals(i.IntentId, "sales_summary", StringComparison.OrdinalIgnoreCase));

        var deniedSalesResp = await invOnlyClient.PostAsJsonAsync(
            "/api/assistant/query",
            new AskAssistantRequest("Show total sales revenue", Mode: "Lite"));
        Assert.Equal(HttpStatusCode.OK, deniedSalesResp.StatusCode);

        var deniedBody = await deniedSalesResp.Content.ReadFromJsonAsync<AiResponse>();
        Assert.NotNull(deniedBody);
        Assert.False(deniedBody!.Success);
        Assert.False(string.IsNullOrWhiteSpace(deniedBody.Data.Summary));

        // 3. User with assistant.query WITHOUT inventory.stock.read is denied access to enabled Inventory module
        var (assistantOnlyEmail, assistantOnlyPass) = await CreateUserWithPermissionsAsync(
            adminClient,
            [AssistantPermissions.Query]);
        using var assistantOnlyClient = await _factory.CreateAuthenticatedClientAsync(assistantOnlyEmail, assistantOnlyPass);

        var deniedInvResp = await assistantOnlyClient.PostAsJsonAsync(
            "/api/assistant/query",
            new AskAssistantRequest("What is the current stock value?", Mode: "Lite"));
        Assert.Equal(HttpStatusCode.OK, deniedInvResp.StatusCode);

        var deniedInvBody = await deniedInvResp.Content.ReadFromJsonAsync<AiResponse>();
        Assert.NotNull(deniedInvBody);
        Assert.False(deniedInvBody!.Success);
        Assert.Contains(InventoryPermissions.StockRead, deniedInvBody.Data.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AskAssistant_WhenSmartEndpointUnavailable_FallsBackToLiteMode()
    {
        await using var fallbackFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Assistant:DefaultMode"] = "Smart",
                ["Assistant:LocalNlpEndpoint"] = "http://127.0.0.1:1/api/chat",
                ["Assistant:RequestTimeoutSeconds"] = "2"
            }));
        });

        using var adminClient = fallbackFactory.CreateClient();
        var loginResp = await adminClient.PostAsJsonAsync(
            "/api/v1/identity/auth/login",
            new LoginRequest(ApiWebApplicationFactory.DefaultAdminEmail, ApiWebApplicationFactory.DefaultAdminPassword));
        loginResp.EnsureSuccessStatusCode();
        var auth = await loginResp.Content.ReadFromJsonAsync<AuthTokenResponse>();
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        var response = await adminClient.PostAsJsonAsync(
            "/api/assistant/query",
            new AskAssistantRequest("What is the current stock value?", Mode: "Smart"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var aiResponse = await response.Content.ReadFromJsonAsync<AiResponse>();
        Assert.NotNull(aiResponse);
        Assert.True(aiResponse!.Success);
        Assert.Equal("RuleBased", aiResponse.Provider);
        Assert.False(string.IsNullOrWhiteSpace(aiResponse.Warning));
        Assert.Contains("Lite", aiResponse.Warning, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<(string Email, string Password)> CreateUserWithPermissionsAsync(
        HttpClient adminClient,
        string[] permissionCodes)
    {
        var roleResp = await adminClient.PostAsJsonAsync(
            "/api/v1/identity/roles",
            new CreateRoleRequest($"Role-{Guid.NewGuid():N}"[..16], "Assistant integration test role"));
        roleResp.EnsureSuccessStatusCode();
        var role = await roleResp.Content.ReadFromJsonAsync<RoleDto>();

        if (permissionCodes.Length > 0)
        {
            var permResp = await adminClient.PutAsJsonAsync(
                $"/api/v1/identity/roles/{role!.Id}/permissions",
                new AssignRolePermissionsRequest(permissionCodes));
            permResp.EnsureSuccessStatusCode();
        }

        var email = $"ast-{Guid.NewGuid():N}@example.com";
        const string password = "User!Strong#Pass2026";
        var userResp = await adminClient.PostAsJsonAsync(
            "/api/v1/identity/users",
            new CreateUserRequest(email, "Assistant Test User", password, [role!.Id]));
        userResp.EnsureSuccessStatusCode();

        return (email, password);
    }
}
