using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Identity;
using OpenFlowErp.Modules.Identity.Application;
using OpenFlowErp.Modules.Identity.Domain;
using OpenFlowErp.Modules.Identity.Persistence;
using OpenFlowErp.Modules.Identity.Security;

namespace OpenFlowErp.Tests.Integration.Postgres;

public sealed class PostgresIdentityTests : IClassFixture<PostgresDatabaseFixture>, IAsyncLifetime
{
    private readonly PostgresDatabaseFixture _database;
    private ServiceProvider? _services;

    public PostgresIdentityTests(PostgresDatabaseFixture database) => _database = database;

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
        _services = services.BuildServiceProvider();

        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ModuleDatabaseMigrator>().MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<IdentityPermissionSynchronizer>().SynchronizeAsync();
    }

    public async Task DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task PostgresIdentitySchema_ContainsAllRbacAndAuthTables()
    {
        await using var scope = _services!.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        Assert.IsType<PostgresIdentityDbContext>(db);
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());

        await using var conn = new NpgsqlConnection(_database.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = 'identity'",
            conn);

        var tables = new HashSet<string>(StringComparer.Ordinal);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            tables.Add(reader.GetString(0));
        }

        Assert.Contains("users", tables);
        Assert.Contains("roles", tables);
        Assert.Contains("permissions", tables);
        Assert.Contains("user_roles", tables);
        Assert.Contains("role_permissions", tables);
        Assert.Contains("refresh_tokens", tables);
        Assert.Contains("password_reset_tokens", tables);
        Assert.Contains("security_audit_logs", tables);
    }

    [PostgresFact]
    public async Task PostgresRefreshToken_EnforcesHashUniquenessAndConcurrency()
    {
        var user = new UserAccount($"pg-rt-{Guid.NewGuid():N}@example.com", "PG RT");
        var token = new RefreshToken(user.Id, $"pg-hash-{Guid.NewGuid():N}", Guid.NewGuid(), DateTimeOffset.UtcNow.AddDays(7));

        await using (var s1 = _services!.CreateAsyncScope())
        {
            var db = s1.ServiceProvider.GetRequiredService<IdentityDbContext>();
            db.Users.Add(user);
            db.RefreshTokens.Add(token);
            await db.SaveChangesAsync();
        }

        await using var sA = _services!.CreateAsyncScope();
        await using var sB = _services!.CreateAsyncScope();
        var dbA = sA.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var dbB = sB.ServiceProvider.GetRequiredService<IdentityDbContext>();

        var tA = await dbA.RefreshTokens.FirstAsync(t => t.Id == token.Id);
        var tB = await dbB.RefreshTokens.FirstAsync(t => t.Id == token.Id);

        tA.Revoke(DateTimeOffset.UtcNow, Guid.NewGuid());
        await dbA.SaveChangesAsync();

        tB.Revoke(DateTimeOffset.UtcNow, Guid.NewGuid());
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => dbB.SaveChangesAsync());
    }

    [PostgresFact]
    public async Task PostgresAuthService_HandlesConcurrentRefreshRotationSafely()
    {
        var email = $"pg-auth-{Guid.NewGuid():N}@example.com";
        const string password = "PgAuth!Strong#Pass2026";

        await using (var setup = _services!.CreateAsyncScope())
        {
            var admin = setup.ServiceProvider.GetRequiredService<IdentityAdminService>();
            var db = setup.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var pwd = setup.ServiceProvider.GetRequiredService<IPasswordService>();

            var user = new UserAccount(email, "PG Auth User");
            user.SetPasswordHash(pwd.HashPassword(user, password));
            db.Users.Add(user);
            await db.SaveChangesAsync();
        }

        string initialRefresh;
        await using (var loginScope = _services!.CreateAsyncScope())
        {
            var auth = loginScope.ServiceProvider.GetRequiredService<IdentityAuthService>();
            var issued = await auth.LoginAsync(new LoginRequest(email, password), "127.0.0.1", CancellationToken.None);
            initialRefresh = issued.RawRefreshToken;
        }

        var t1 = Task.Run(async () =>
        {
            await using var s = _services!.CreateAsyncScope();
            return await s.ServiceProvider.GetRequiredService<IdentityAuthService>()
                .RefreshAsync(initialRefresh, "127.0.0.1", CancellationToken.None);
        });

        var t2 = Task.Run(async () =>
        {
            await using var s = _services!.CreateAsyncScope();
            return await s.ServiceProvider.GetRequiredService<IdentityAuthService>()
                .RefreshAsync(initialRefresh, "127.0.0.1", CancellationToken.None);
        });

        var outcomes = await Task.WhenAll(
            t1.ContinueWith(t => t.IsCompletedSuccessfully),
            t2.ContinueWith(t => t.IsCompletedSuccessfully));

        Assert.Single(outcomes, ok => ok);
        Assert.Single(outcomes, ok => !ok);
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "OpenFlowErp.Tests.Integration";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
