using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Identity.Persistence;

namespace OpenFlowErp.Tests.Integration.Postgres;

/// <summary>
/// Validates the production migration path: the idempotent SQL script (what CI publishes and operators apply)
/// creates the schema on an empty database and is safe to apply repeatedly.
/// </summary>
public sealed class PostgresIdempotentScriptTests : IClassFixture<PostgresDatabaseFixture>
{
    private readonly PostgresDatabaseFixture _database;

    public PostgresIdempotentScriptTests(PostgresDatabaseFixture database) => _database = database;

    [PostgresFact]
    public async Task IdempotentScript_AppliesToEmptyDatabase_AndCanBeReapplied()
    {
        await using var context = CreateContext();
        var script = context.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);

        await ExecuteAsync(script);
        await ExecuteAsync(script);

        Assert.Empty(await context.Database.GetPendingMigrationsAsync());
        Assert.False(context.Database.HasPendingModelChanges());
        Assert.Equal(context.Database.GetMigrations(), await context.Database.GetAppliedMigrationsAsync());
    }

    private PostgresIdentityDbContext CreateContext()
    {
        var builder = new DbContextOptionsBuilder<PostgresIdentityDbContext>();
        ModuleDbContextOptions.Configure(builder, DatabaseProvider.PostgreSQL, _database.ConnectionString, IdentityDbContext.SchemaName);
        return new PostgresIdentityDbContext(builder.Options);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
