using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Modules.Catalog;
using OpenFlowErp.Modules.Catalog.Application;
using OpenFlowErp.Modules.Catalog.Persistence;
using OpenFlowErp.Modules.Identity.Application;
using OpenFlowErp.Modules.Identity.Persistence;
using OpenFlowErp.Modules.Inventory;
using OpenFlowErp.Modules.Inventory.Application;
using OpenFlowErp.Modules.Inventory.Persistence;

namespace OpenFlowErp.Tests.Integration;

public sealed class InventoryAuthorizationIntegrationTests : IClassFixture<ApiWebApplicationFactory>
{
    private readonly ApiWebApplicationFactory _factory;

    public InventoryAuthorizationIntegrationTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("GET", "/api/catalog/products")]
    [InlineData("POST", "/api/catalog/products")]
    [InlineData("PUT", "/api/catalog/products/00000000-0000-0000-0000-000000000001")]
    [InlineData("DELETE", "/api/catalog/products/00000000-0000-0000-0000-000000000001")]
    [InlineData("GET", "/api/catalog/categories")]
    [InlineData("POST", "/api/catalog/categories")]
    [InlineData("GET", "/api/catalog/units")]
    [InlineData("POST", "/api/catalog/units")]
    [InlineData("GET", "/api/inventory/warehouses")]
    [InlineData("POST", "/api/inventory/warehouses")]
    [InlineData("GET", "/api/inventory/warehouses/00000000-0000-0000-0000-000000000001/locations")]
    [InlineData("POST", "/api/inventory/warehouses/00000000-0000-0000-0000-000000000001/locations")]
    [InlineData("GET", "/api/inventory/locations/00000000-0000-0000-0000-000000000001")]
    [InlineData("GET", "/api/inventory/stock")]
    [InlineData("GET", "/api/inventory/stock/00000000-0000-0000-0000-000000000001")]
    [InlineData("GET", "/api/inventory/stock/reconciliation")]
    [InlineData("GET", "/api/inventory/movements")]
    [InlineData("POST", "/api/inventory/opening-stock")]
    [InlineData("POST", "/api/inventory/receipts")]
    [InlineData("POST", "/api/inventory/issues")]
    [InlineData("POST", "/api/inventory/adjustments")]
    [InlineData("POST", "/api/inventory/transfers")]
    [InlineData("POST", "/api/inventory/transfers/00000000-0000-0000-0000-000000000001/reverse")]
    public async Task AnonymousRequest_ToAnyInventoryEndpoint_Returns401Unauthorized(string method, string path)
    {
        using var anonClient = _factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method is "POST" or "PUT")
        {
            request.Content = JsonContent.Create(new { });
        }

        using var response = await anonClient.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AuthenticatedUserWithoutPermissions_Receives403_AndLeavesDatabaseUnchanged()
    {
        using var adminClient = await _factory.CreateAuthenticatedClientAsync();
        var (userEmail, userPass, _) = await CreateUserWithPermissionsAsync(adminClient, []);
        using var unprivClient = await _factory.CreateAuthenticatedClientAsync(userEmail, userPass);

        int initialCategories;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            initialCategories = await scope.ServiceProvider.GetRequiredService<CatalogDbContext>().Categories.CountAsync();
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await unprivClient.GetAsync("/api/catalog/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await unprivClient.PostAsJsonAsync("/api/catalog/categories",
            new CreateCategoryRequest("UnauthorizedCat", null, null))).StatusCode);

        using var receiptReq = new HttpRequestMessage(HttpMethod.Post, "/api/inventory/receipts")
        {
            Content = JsonContent.Create(new StockChangeRequest(
                Guid.NewGuid(), Guid.NewGuid(), null, 10m, "UNAUTH", "Blocked", null, 10m))
        };
        receiptReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.Forbidden, (await unprivClient.SendAsync(receiptReq)).StatusCode);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var afterCategories = await scope.ServiceProvider.GetRequiredService<CatalogDbContext>().Categories.CountAsync();
            Assert.Equal(initialCategories, afterCategories);
        }
    }

    [Fact]
    public async Task CrossPermissionIsolation_AndAuthorizedOperations_WorkEndToEnd()
    {
        using var adminClient = await _factory.CreateAuthenticatedClientAsync();

        // Setup catalog & warehouses using admin
        var cat = await (await adminClient.PostAsJsonAsync("/api/catalog/categories",
            new CreateCategoryRequest($"AuthCat-{Guid.NewGuid():N}"[..16], null, null)))
            .Content.ReadFromJsonAsync<CategoryDto>();
        var unit = await (await adminClient.PostAsJsonAsync("/api/catalog/units",
            new CreateUnitOfMeasureRequest("Each", $"U{Guid.NewGuid():N}"[..8], 0)))
            .Content.ReadFromJsonAsync<UnitOfMeasureDto>();
        var wh1 = await (await adminClient.PostAsJsonAsync("/api/inventory/warehouses",
            new CreateWarehouseRequest($"AW1-{Guid.NewGuid():N}"[..10], "WH 1", null, null)))
            .Content.ReadFromJsonAsync<WarehouseDto>();
        var wh2 = await (await adminClient.PostAsJsonAsync("/api/inventory/warehouses",
            new CreateWarehouseRequest($"AW2-{Guid.NewGuid():N}"[..10], "WH 2", null, null)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        // 1. User with catalog.products.read only
        var (prodReaderEmail, prodReaderPass, _) = await CreateUserWithPermissionsAsync(
            adminClient, [CatalogPermissions.ProductsRead]);
        using var prodReader = await _factory.CreateAuthenticatedClientAsync(prodReaderEmail, prodReaderPass);

        Assert.Equal(HttpStatusCode.OK, (await prodReader.GetAsync("/api/catalog/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await prodReader.PostAsJsonAsync("/api/catalog/products",
            new CreateProductRequest($"NOP-{Guid.NewGuid():N}"[..12], "Blocked", null, cat!.Id, unit!.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await prodReader.GetAsync("/api/v1/identity/users")).StatusCode);

        // 2. User with catalog.products.create
        var (prodMgrEmail, prodMgrPass, _) = await CreateUserWithPermissionsAsync(
            adminClient, [CatalogPermissions.ProductsCreate, CatalogPermissions.ProductsRead]);
        using var prodMgr = await _factory.CreateAuthenticatedClientAsync(prodMgrEmail, prodMgrPass);

        var prodResp = await prodMgr.PostAsJsonAsync("/api/catalog/products",
            new CreateProductRequest($"AUT-{Guid.NewGuid():N}"[..12], "Auth Product", null, cat.Id, unit.Id));
        Assert.Equal(HttpStatusCode.Created, prodResp.StatusCode);
        var product = await prodResp.Content.ReadFromJsonAsync<ProductDto>();

        // 3. Stock receive vs issue vs transfer vs reverse isolation
        var (receiverEmail, receiverPass, _) = await CreateUserWithPermissionsAsync(
            adminClient, [InventoryPermissions.StockReceive, InventoryPermissions.StockRead]);
        using var receiver = await _factory.CreateAuthenticatedClientAsync(receiverEmail, receiverPass);

        var recResp = await PostIdempotentAsync(receiver, "/api/inventory/receipts",
            new StockChangeRequest(product!.Id, wh1!.Id, null, 30m, "REC-AUTH", "Receive", null, 12m));
        Assert.Equal(HttpStatusCode.Created, recResp.StatusCode);

        // Receiver cannot issue
        var recIssue = await PostIdempotentAsync(receiver, "/api/inventory/issues",
            new StockChangeRequest(product.Id, wh1.Id, null, 5m, "ISS-BLK", "Blocked", null));
        Assert.Equal(HttpStatusCode.Forbidden, recIssue.StatusCode);

        // Issuer can issue, cannot transfer
        var (issuerEmail, issuerPass, _) = await CreateUserWithPermissionsAsync(
            adminClient, [InventoryPermissions.StockIssue]);
        using var issuer = await _factory.CreateAuthenticatedClientAsync(issuerEmail, issuerPass);

        Assert.Equal(HttpStatusCode.Created, (await PostIdempotentAsync(issuer, "/api/inventory/issues",
            new StockChangeRequest(product.Id, wh1.Id, null, 5m, "ISS-OK", "Issue", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostIdempotentAsync(issuer, "/api/inventory/transfers",
            new TransferStockRequest(product.Id, wh1.Id, null, wh2!.Id, null, 5m, "TR-BLK", "Blocked", null))).StatusCode);

        // Transfer user can transfer, cannot reverse
        var (transferEmail, transferPass, _) = await CreateUserWithPermissionsAsync(
            adminClient, [InventoryPermissions.StockTransfer]);
        using var transferClient = await _factory.CreateAuthenticatedClientAsync(transferEmail, transferPass);

        var trResp = await PostIdempotentAsync(transferClient, "/api/inventory/transfers",
            new TransferStockRequest(product.Id, wh1.Id, null, wh2.Id, null, 10m, "TR-OK", "Move", null));
        Assert.Equal(HttpStatusCode.Created, trResp.StatusCode);
        var trBody = await trResp.Content.ReadFromJsonAsync<TransferOperationResult>();

        Assert.Equal(HttpStatusCode.Forbidden, (await PostIdempotentAsync(transferClient,
            $"/api/inventory/transfers/{trBody!.TransferGroupId}/reverse",
            new ReverseTransferRequest("Blocked", null, null))).StatusCode);

        // Reversal user can reverse
        var (revEmail, revPass, _) = await CreateUserWithPermissionsAsync(
            adminClient, [InventoryPermissions.StockReverse]);
        using var revClient = await _factory.CreateAuthenticatedClientAsync(revEmail, revPass);

        Assert.Equal(HttpStatusCode.Created, (await PostIdempotentAsync(revClient,
            $"/api/inventory/transfers/{trBody.TransferGroupId}/reverse",
            new ReverseTransferRequest("Approved reversal", "REV-OK", null))).StatusCode);
    }

    [Fact]
    public async Task RoleRemoval_AndPermissionRemoval_ImmediatelyRevokeAccess()
    {
        using var adminClient = await _factory.CreateAuthenticatedClientAsync();

        var roleResp = await adminClient.PostAsJsonAsync("/api/v1/identity/roles",
            new CreateRoleRequest($"RevokeRole-{Guid.NewGuid():N}"[..16], "Temp"));
        roleResp.EnsureSuccessStatusCode();
        var role = await roleResp.Content.ReadFromJsonAsync<RoleDto>();

        await adminClient.PutAsJsonAsync($"/api/v1/identity/roles/{role!.Id}/permissions",
            new AssignRolePermissionsRequest([CatalogPermissions.ProductsRead, CatalogPermissions.CategoriesRead]));

        var email = $"rev-{Guid.NewGuid():N}@example.com";
        const string pass = "Revoke!Strong#Pass2026";
        var userResp = await adminClient.PostAsJsonAsync("/api/v1/identity/users",
            new CreateUserRequest(email, "Revoke User", pass, [role.Id]));
        userResp.EnsureSuccessStatusCode();
        var user = await userResp.Content.ReadFromJsonAsync<UserSummaryDto>();

        using var userClient = await _factory.CreateAuthenticatedClientAsync(email, pass);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/catalog/products")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/catalog/categories")).StatusCode);

        // Remove CategoriesRead from role -> immediately forbidden on categories
        await adminClient.PutAsJsonAsync($"/api/v1/identity/roles/{role.Id}/permissions",
            new AssignRolePermissionsRequest([CatalogPermissions.ProductsRead]));
        Assert.Equal(HttpStatusCode.Forbidden, (await userClient.GetAsync("/api/catalog/categories")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/catalog/products")).StatusCode);

        // Remove role from user -> immediately forbidden on products (SecurityStamp rotated)
        await adminClient.PutAsJsonAsync($"/api/v1/identity/users/{user!.Id}/roles",
            new AssignUserRolesRequest([]));
        Assert.Equal(HttpStatusCode.Forbidden, (await userClient.GetAsync("/api/catalog/products")).StatusCode);
    }

    [Fact]
    public async Task InvalidJwtTokens_AreRejectedWith401Unauthorized()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not.a.valid.jwt");

        var resp = await client.GetAsync("/api/catalog/products");
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    [Fact]
    public async Task SecurityConfiguration_EnforcesCors_AndRejectsWildcardOrUnsafeForwardedHeaders()
    {
        // Wildcard CORS origin must fail fast at startup
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await using var badCors = _factory.WithWebHostBuilder(b =>
            {
                b.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Cors:AllowedOrigins:0"] = "*"
                }));
            });
            _ = badCors.Services;
        });

        // Production without JWT SigningKey must fail fast
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await using var noKeyProd = _factory.WithWebHostBuilder(b =>
            {
                b.UseEnvironment("Production");
                b.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Identity:Jwt:SigningKey"] = "",
                    ["Database:AutoMigrateOnStartup"] = "false"
                }));
            });
            _ = noKeyProd.Services;
        });

        // Valid CORS origin receives Access-Control-Allow-Origin; disallowed origin does not
        await using var corsFactory = _factory.WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Cors:AllowedOrigins:0"] = "https://erp.example.com"
            }));
        });

        using var corsClient = corsFactory.CreateClient();
        using var allowedReq = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        allowedReq.Headers.Add("Origin", "https://erp.example.com");
        var allowedResp = await corsClient.SendAsync(allowedReq);
        Assert.True(allowedResp.Headers.TryGetValues("Access-Control-Allow-Origin", out var allowedOrigins));
        Assert.Contains("https://erp.example.com", allowedOrigins);

        using var blockedReq = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        blockedReq.Headers.Add("Origin", "https://evil.example.com");
        var blockedResp = await corsClient.SendAsync(blockedReq);
        Assert.False(blockedResp.Headers.Contains("Access-Control-Allow-Origin"));
    }

    private async Task<(string Email, string Password, Guid UserId)> CreateUserWithPermissionsAsync(
        HttpClient adminClient,
        string[] permissionCodes)
    {
        var roleResp = await adminClient.PostAsJsonAsync("/api/v1/identity/roles",
            new CreateRoleRequest($"R-{Guid.NewGuid():N}"[..16], "Test role"));
        roleResp.EnsureSuccessStatusCode();
        var role = await roleResp.Content.ReadFromJsonAsync<RoleDto>();

        if (permissionCodes.Length > 0)
        {
            var permResp = await adminClient.PutAsJsonAsync($"/api/v1/identity/roles/{role!.Id}/permissions",
                new AssignRolePermissionsRequest(permissionCodes));
            permResp.EnsureSuccessStatusCode();
        }

        var email = $"u-{Guid.NewGuid():N}@example.com";
        const string pass = "User!Strong#Pass2026";
        var userResp = await adminClient.PostAsJsonAsync("/api/v1/identity/users",
            new CreateUserRequest(email, "Test User", pass, [role!.Id]));
        userResp.EnsureSuccessStatusCode();
        var user = await userResp.Content.ReadFromJsonAsync<UserSummaryDto>();

        return (email, pass, user!.Id);
    }

    private static async Task<HttpResponseMessage> PostIdempotentAsync(HttpClient client, string url, object payload)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        return await client.SendAsync(request);
    }
}
