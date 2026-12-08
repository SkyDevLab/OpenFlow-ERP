using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Identity.Domain;
using OpenFlowErp.Modules.Identity.Persistence;

namespace OpenFlowErp.Tests.Integration;

public sealed class SqliteMigrationTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync() => await _connection.DisposeAsync();

    [Fact]
    public async Task Migrate_CreatesPrefixedTablesAndModuleHistoryTable()
    {
        var tables = await QueryStringsAsync("SELECT name FROM sqlite_master WHERE type = 'table'");

        Assert.Contains("identity_users", tables);
        Assert.Contains("__EFMigrationsHistory_identity", tables);
        Assert.DoesNotContain("__EFMigrationsHistory", tables);

        var applied = await QueryStringsAsync("SELECT MigrationId FROM \"__EFMigrationsHistory_identity\"");
        await using var context = CreateContext();
        Assert.Equal(context.Database.GetMigrations(), applied);
        Assert.Empty(await context.Database.GetPendingMigrationsAsync());
    }

    [Fact]
    public async Task Migrate_IsIdempotent()
    {
        await using var context = CreateContext();

        await context.Database.MigrateAsync();

        Assert.Empty(await context.Database.GetPendingMigrationsAsync());
    }

    [Fact]
    public async Task MigrationScript_CreatesSchemaOnFreshDatabase()
    {
        string script;
        await using (var context = CreateContext())
        {
            script = context.GetService<IMigrator>().GenerateScript();
        }

        await using var fresh = new SqliteConnection("Data Source=:memory:");
        await fresh.OpenAsync();
        await using (var command = fresh.CreateCommand())
        {
            command.CommandText = script;
            await command.ExecuteNonQueryAsync();
        }

        var builder = new DbContextOptionsBuilder<SqliteIdentityDbContext>();
        ModuleDbContextOptions.Configure(builder, DatabaseProvider.Sqlite, "Data Source=:memory:", IdentityDbContext.SchemaName);
        builder.UseSqlite(fresh);
        await using var verify = new SqliteIdentityDbContext(builder.Options);

        Assert.Empty(await verify.Database.GetPendingMigrationsAsync());
        verify.Users.Add(new UserAccount("script@example.com", "Script"));
        await verify.SaveChangesAsync();
    }

    [Fact]
    public async Task UniqueEmailIndex_RejectsDuplicates()
    {
        await using (var context = CreateContext())
        {
            context.Users.Add(new UserAccount("dup@example.com", "First"));
            await context.SaveChangesAsync();
        }

        await using var second = CreateContext();
        second.Users.Add(new UserAccount("dup@example.com", "Second"));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => second.SaveChangesAsync());
        var sqlite = Assert.IsType<SqliteException>(ex.InnerException);
        Assert.Equal(19, sqlite.SqliteErrorCode); // SQLITE_CONSTRAINT
    }

    private SqliteIdentityDbContext CreateContext()
    {
        var builder = new DbContextOptionsBuilder<SqliteIdentityDbContext>();
        ModuleDbContextOptions.Configure(builder, DatabaseProvider.Sqlite, "Data Source=:memory:", IdentityDbContext.SchemaName);
        builder.UseSqlite(_connection);
        builder.AddInterceptors(new AuditTimestampsInterceptor(TimeProvider.System));
        return new SqliteIdentityDbContext(builder.Options);
    }

    private async Task<List<string>> QueryStringsAsync(string sql)
    {
        var result = new List<string>();
        await using var command = _connection.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            result.Add(reader.GetString(0));
        }

        return result;
    }
}
