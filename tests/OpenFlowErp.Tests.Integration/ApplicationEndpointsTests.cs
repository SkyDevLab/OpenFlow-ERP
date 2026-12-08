using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Modules.Identity.Domain;
using OpenFlowErp.Modules.Identity.Persistence;

namespace OpenFlowErp.Tests.Integration;

public sealed class ApplicationEndpointsTests : IClassFixture<ApiWebApplicationFactory>
{
    private readonly ApiWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public ApplicationEndpointsTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task RootEndpoint_ReturnsApplicationAndRegisteredModules()
    {
        var response = await _client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("OpenFlowErp", payload.GetProperty("application").GetString());
        Assert.Equal("Running", payload.GetProperty("status").GetString());

        var modules = payload.GetProperty("modules").EnumerateArray().ToList();
        Assert.Contains(modules, m => m.GetProperty("name").GetString() == "identity");
    }

    [Fact]
    public async Task IdentityStatusEndpoint_ReturnsFoundationReady()
    {
        var response = await _client.GetAsync("/api/v1/identity/status");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("identity", payload.GetProperty("module").GetString());
        Assert.Equal("AuthenticationAndRbacReady", payload.GetProperty("status").GetString());
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/health/ready")]
    [InlineData("/health/live")]
    public async Task HealthEndpoints_ReturnHealthyOk(string path)
    {
        var response = await _client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Healthy", payload.GetProperty("status").GetString());
    }

    [Fact]
    public async Task OpenApiEndpoint_IsAvailableInDevelopment()
    {
        var response = await _client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"openapi\"", json);
    }

    [Fact]
    public async Task SqliteDatabase_SupportsMigrationsAndEntityPersistence()
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        Assert.IsType<SqliteIdentityDbContext>(dbContext);
        Assert.True(await dbContext.Database.CanConnectAsync());
        Assert.Empty(await dbContext.Database.GetPendingMigrationsAsync());

        var email = $"test-{Guid.NewGuid():N}@example.com";
        dbContext.Users.Add(new UserAccount(email, "Test User"));
        await dbContext.SaveChangesAsync();

        var saved = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Email == email);

        Assert.NotNull(saved);
        Assert.Equal("Test User", saved.DisplayName);
        Assert.NotEqual(default, saved.CreatedAtUtc);
        Assert.Equal(TimeSpan.Zero, saved.CreatedAtUtc.Offset);
    }
}
