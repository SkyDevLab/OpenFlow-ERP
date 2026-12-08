using System.Net;
using System.Net.Http.Json;
using OpenFlowErp.Modules.Identity.Application;

namespace OpenFlowErp.Tests.Integration;

public sealed class PurchasingSalesAuthorizationIntegrationTests : IClassFixture<ApiWebApplicationFactory>
{
    private readonly ApiWebApplicationFactory _factory;

    public PurchasingSalesAuthorizationIntegrationTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    // Purchasing endpoints
    [InlineData("GET", "/api/purchasing/suppliers")]
    [InlineData("GET", "/api/purchasing/suppliers/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/purchasing/suppliers")]
    [InlineData("PUT", "/api/purchasing/suppliers/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/purchasing/suppliers/00000000-0000-0000-0000-000000000001/deactivate")]
    [InlineData("POST", "/api/purchasing/suppliers/00000000-0000-0000-0000-000000000001/activate")]
    [InlineData("GET", "/api/purchasing/orders")]
    [InlineData("GET", "/api/purchasing/orders/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/purchasing/orders")]
    [InlineData("PUT", "/api/purchasing/orders/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/purchasing/orders/00000000-0000-0000-0000-000000000001/submit")]
    [InlineData("POST", "/api/purchasing/orders/00000000-0000-0000-0000-000000000001/cancel")]
    [InlineData("POST", "/api/purchasing/orders/00000000-0000-0000-0000-000000000001/receive")]
    [InlineData("GET", "/api/purchasing/bills")]
    [InlineData("GET", "/api/purchasing/bills/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/purchasing/orders/00000000-0000-0000-0000-000000000001/bills")]
    [InlineData("POST", "/api/purchasing/bills")]
    [InlineData("POST", "/api/purchasing/bills/00000000-0000-0000-0000-000000000001/submit")]
    [InlineData("POST", "/api/purchasing/bills/00000000-0000-0000-0000-000000000001/post")]
    [InlineData("POST", "/api/purchasing/bills/00000000-0000-0000-0000-000000000001/cancel")]
    // Sales endpoints
    [InlineData("GET", "/api/sales/customers")]
    [InlineData("GET", "/api/sales/customers/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/sales/customers")]
    [InlineData("PUT", "/api/sales/customers/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/sales/customers/00000000-0000-0000-0000-000000000001/deactivate")]
    [InlineData("POST", "/api/sales/customers/00000000-0000-0000-0000-000000000001/activate")]
    [InlineData("GET", "/api/sales/quotations")]
    [InlineData("GET", "/api/sales/quotations/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/sales/quotations")]
    [InlineData("PUT", "/api/sales/quotations/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/sales/quotations/00000000-0000-0000-0000-000000000001/send")]
    [InlineData("POST", "/api/sales/quotations/00000000-0000-0000-0000-000000000001/cancel")]
    [InlineData("POST", "/api/sales/quotations/00000000-0000-0000-0000-000000000001/convert")]
    [InlineData("GET", "/api/sales/orders")]
    [InlineData("GET", "/api/sales/orders/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/sales/orders")]
    [InlineData("PUT", "/api/sales/orders/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/sales/orders/00000000-0000-0000-0000-000000000001/confirm")]
    [InlineData("POST", "/api/sales/orders/00000000-0000-0000-0000-000000000001/cancel")]
    [InlineData("POST", "/api/sales/orders/00000000-0000-0000-0000-000000000001/deliver")]
    [InlineData("GET", "/api/sales/invoices")]
    [InlineData("GET", "/api/sales/invoices/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/sales/orders/00000000-0000-0000-0000-000000000001/invoices")]
    [InlineData("POST", "/api/sales/invoices")]
    [InlineData("POST", "/api/sales/invoices/00000000-0000-0000-0000-000000000001/submit")]
    [InlineData("POST", "/api/sales/invoices/00000000-0000-0000-0000-000000000001/post")]
    [InlineData("POST", "/api/sales/invoices/00000000-0000-0000-0000-000000000001/cancel")]
    public async Task AnonymousRequest_ToAnyPurchasingOrSalesEndpoint_Returns401Unauthorized(string method, string path)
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
    public async Task AuthenticatedUserWithoutPermissions_ToPurchasingAndSalesEndpoints_Returns403Forbidden()
    {
        using var adminClient = await _factory.CreateAuthenticatedClientAsync();
        var (email, password) = await CreateUserWithNoPermissionsAsync(adminClient);
        using var unprivClient = await _factory.CreateAuthenticatedClientAsync(email, password);

        var endpoints = new (HttpMethod Method, string Path)[]
        {
            (HttpMethod.Get, "/api/purchasing/suppliers"),
            (HttpMethod.Post, "/api/purchasing/suppliers"),
            (HttpMethod.Get, "/api/purchasing/orders"),
            (HttpMethod.Post, "/api/purchasing/orders"),
            (HttpMethod.Get, "/api/purchasing/bills"),
            (HttpMethod.Post, "/api/purchasing/bills"),
            (HttpMethod.Post, "/api/purchasing/bills/00000000-0000-0000-0000-000000000001/post"),
            (HttpMethod.Get, "/api/sales/customers"),
            (HttpMethod.Post, "/api/sales/customers"),
            (HttpMethod.Get, "/api/sales/quotations"),
            (HttpMethod.Post, "/api/sales/quotations"),
            (HttpMethod.Get, "/api/sales/orders"),
            (HttpMethod.Post, "/api/sales/orders"),
            (HttpMethod.Get, "/api/sales/invoices"),
            (HttpMethod.Post, "/api/sales/invoices"),
            (HttpMethod.Post, "/api/sales/invoices/00000000-0000-0000-0000-000000000001/post")
        };

        foreach (var (method, path) in endpoints)
        {
            using var request = new HttpRequestMessage(method, path);
            if (method == HttpMethod.Post || method == HttpMethod.Put)
            {
                request.Content = JsonContent.Create(new { });
            }

            using var response = await unprivClient.SendAsync(request);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    private static async Task<(string Email, string Password)> CreateUserWithNoPermissionsAsync(HttpClient adminClient)
    {
        var roleResp = await adminClient.PostAsJsonAsync(
            "/api/v1/identity/roles",
            new CreateRoleRequest($"R-{Guid.NewGuid():N}"[..16], "No permissions test role"));
        roleResp.EnsureSuccessStatusCode();
        var role = await roleResp.Content.ReadFromJsonAsync<RoleDto>();

        var email = $"u-{Guid.NewGuid():N}@example.com";
        const string pass = "User!Strong#Pass2026";
        var userResp = await adminClient.PostAsJsonAsync(
            "/api/v1/identity/users",
            new CreateUserRequest(email, "Unprivileged User", pass, [role!.Id]));
        userResp.EnsureSuccessStatusCode();

        return (email, pass);
    }
}
