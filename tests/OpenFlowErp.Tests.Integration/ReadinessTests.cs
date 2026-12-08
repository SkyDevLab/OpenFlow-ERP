using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Infrastructure.Persistence;

namespace OpenFlowErp.Tests.Integration;

public sealed class PendingMigrationReadinessTests : IClassFixture<UnmigratedApiWebApplicationFactory>
{
    private readonly UnmigratedApiWebApplicationFactory _factory;

    public PendingMigrationReadinessTests(UnmigratedApiWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Readiness_IsUnhealthy_WhenModuleMigrationsArePending()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Unhealthy", payload.GetProperty("status").GetString());
        var database = payload.GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("name").GetString() == "database");
        var description = database.GetProperty("description").GetString();
        Assert.Matches(@"Module 'identity': \d+ pending migration", description);
    }

    [Fact]
    public async Task Liveness_IsHealthy_WhenMigrationsArePending()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Migrator_ReportsPendingMigrationsPerModule()
    {
        using var scope = _factory.Services.CreateScope();
        var migrator = scope.ServiceProvider.GetRequiredService<ModuleDatabaseMigrator>();

        var pending = await migrator.GetPendingMigrationsAsync();

        Assert.NotEmpty(pending["identity"]);
    }
}

public sealed class UnreachableDatabaseReadinessTests : IClassFixture<UnreachableDatabaseApiWebApplicationFactory>
{
    private readonly UnreachableDatabaseApiWebApplicationFactory _factory;

    public UnreachableDatabaseReadinessTests(UnreachableDatabaseApiWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Readiness_IsUnhealthy_WithoutExceptionDetails_WhenDatabaseIsUnreachable()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Unhealthy", payload.GetProperty("status").GetString());

        var body = payload.GetRawText();
        Assert.DoesNotContain("Exception", body);
        Assert.DoesNotContain("Data Source", body);
        Assert.DoesNotContain("none.db", body);
    }

    [Fact]
    public async Task Liveness_IsHealthy_WhenDatabaseIsUnreachable()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
