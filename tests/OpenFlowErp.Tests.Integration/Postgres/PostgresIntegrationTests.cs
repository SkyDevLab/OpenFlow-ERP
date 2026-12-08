using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Identity;
using OpenFlowErp.Modules.Identity.Domain;
using OpenFlowErp.Modules.Identity.Persistence;

namespace OpenFlowErp.Tests.Integration.Postgres;

/// <summary>
/// Runs against a real PostgreSQL server in a fresh database per test class. Tests use unique data so they are
/// independent of execution order. See <see cref="PostgresFactAttribute"/> for how a missing server is handled.
/// </summary>
public sealed class PostgresIntegrationTests : IClassFixture<PostgresDatabaseFixture>, IAsyncLifetime
{
    private readonly PostgresDatabaseFixture _database;
    private ServiceProvider? _services;

    public PostgresIntegrationTests(PostgresDatabaseFixture database) => _database = database;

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
        services.AddDatabaseInfrastructure(configuration);
        services.AddModule<IdentityModule>(configuration);
        _services = services.BuildServiceProvider();

        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ModuleDatabaseMigrator>().MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }
    }

    private AsyncServiceScope CreateScope() =>
        (_services ?? throw new InvalidOperationException("PostgreSQL test database was not initialized.")).CreateAsyncScope();

    [PostgresFact]
    public async Task Connection_UsesNpgsqlAndConnects()
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        Assert.IsType<PostgresIdentityDbContext>(context);
        Assert.True(context.Database.IsNpgsql());
        Assert.True(await context.Database.CanConnectAsync());
    }

    [PostgresFact]
    public async Task Migrations_AreAppliedIntoModuleSchemaWithIsolatedHistory()
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        Assert.Empty(await context.Database.GetPendingMigrationsAsync());
        Assert.Equal(context.Database.GetMigrations(), await context.Database.GetAppliedMigrationsAsync());

        var tables = await QueryAsync(
            "SELECT table_schema || '.' || table_name FROM information_schema.tables " +
            "WHERE table_schema NOT IN ('pg_catalog', 'information_schema')");
        Assert.Contains("identity.users", tables);
        Assert.Contains("identity.__EFMigrationsHistory", tables);
        Assert.DoesNotContain(tables, t => t.StartsWith("public.", StringComparison.Ordinal));
    }

    [PostgresFact]
    public async Task Migrate_IsIdempotent_AndReadinessIsHealthy()
    {
        await using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<ModuleDatabaseMigrator>().MigrateAsync();

        var check = ActivatorUtilities.CreateInstance<DatabaseHealthCheck>(scope.ServiceProvider);
        var result = await check.CheckHealthAsync(new HealthCheckContext
        {
            Registration = new HealthCheckRegistration("database", check, HealthStatus.Unhealthy, null)
        });

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [PostgresFact]
    public async Task InsertAndRetrieve_RoundTripsEntityWithUtcAuditTimestamps()
    {
        var email = $"pg-{Guid.NewGuid():N}@example.com";
        Guid id;

        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var user = new UserAccount(email, "Postgres User");
            context.Users.Add(user);
            await context.SaveChangesAsync();
            id = user.Id;
        }

        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var saved = await context.Users.AsNoTracking().SingleAsync(u => u.Id == id);

            Assert.Equal(email, saved.Email);
            Assert.Equal("Postgres User", saved.DisplayName);
            Assert.Equal(TimeSpan.Zero, saved.CreatedAtUtc.Offset);
            Assert.InRange(saved.CreatedAtUtc, DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(1));
            Assert.Null(saved.UpdatedAtUtc);

            var tracked = await context.Users.SingleAsync(u => u.Id == id);
            context.Entry(tracked).Property(u => u.DisplayName).CurrentValue = "Renamed";
            context.Entry(tracked).Property(u => u.CreatedAtUtc).CurrentValue = DateTimeOffset.UnixEpoch;
            await context.SaveChangesAsync();
        }

        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var updated = await context.Users.AsNoTracking().SingleAsync(u => u.Id == id);

            Assert.Equal("Renamed", updated.DisplayName);
            Assert.NotEqual(DateTimeOffset.UnixEpoch, updated.CreatedAtUtc);
            Assert.NotNull(updated.UpdatedAtUtc);
            Assert.True(updated.UpdatedAtUtc >= updated.CreatedAtUtc);
        }
    }

    [PostgresFact]
    public async Task UniqueEmailIndex_RejectsDuplicates()
    {
        var email = $"dup-{Guid.NewGuid():N}@example.com";

        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            context.Users.Add(new UserAccount(email, "First"));
            await context.SaveChangesAsync();
        }

        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            context.Users.Add(new UserAccount(email, "Second"));

            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
            var postgres = Assert.IsType<PostgresException>(ex.InnerException);
            Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
        }
    }

    [PostgresFact]
    public async Task ModelAndMigrations_AreConsistent()
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        Assert.False(context.Database.HasPendingModelChanges());

        var columns = await QueryAsync(
            "SELECT column_name || ':' || data_type FROM information_schema.columns " +
            "WHERE table_schema = 'identity' AND table_name = 'users'");
        Assert.Contains("CreatedAtUtc:timestamp with time zone", columns);
        Assert.Contains("UpdatedAtUtc:timestamp with time zone", columns);
        Assert.Contains("Email:character varying", columns);
    }

    [PostgresFact]
    public async Task DateTimeOffset_ComparisonAndOrdering_Translate()
    {
        var marker = Guid.NewGuid().ToString("N")[..8];
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        for (var i = 0; i < 3; i++)
        {
            context.Users.Add(new UserAccount($"{marker}-{i}@example.com", marker));
            await context.SaveChangesAsync();
            await Task.Delay(5);
        }

        var ordered = await context.Users.AsNoTracking()
            .Where(u => u.DisplayName == marker)
            .OrderByDescending(u => u.CreatedAtUtc)
            .Select(u => new { u.Email, u.CreatedAtUtc })
            .ToListAsync();
        var threshold = ordered[1].CreatedAtUtc;
        var atOrAfter = await context.Users.CountAsync(u => u.DisplayName == marker && u.CreatedAtUtc >= threshold);

        Assert.Equal(
            [$"{marker}-2@example.com", $"{marker}-1@example.com", $"{marker}-0@example.com"],
            ordered.Select(o => o.Email));
        Assert.Equal(2, atOrAfter);
    }

    private async Task<List<string>> QueryAsync(string sql)
    {
        var result = new List<string>();
        await using var connection = new NpgsqlConnection(_database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            result.Add(reader.GetString(0));
        }

        return result;
    }
}
