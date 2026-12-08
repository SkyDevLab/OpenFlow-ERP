using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;

namespace OpenFlowErp.Modules.Identity.Persistence;

internal sealed class SqliteIdentityDbContextFactory : ModuleDesignTimeDbContextFactory<SqliteIdentityDbContext>
{
    protected override DatabaseProvider Provider => DatabaseProvider.Sqlite;

    protected override string Schema => IdentityDbContext.SchemaName;

    protected override SqliteIdentityDbContext CreateContext(DbContextOptions<SqliteIdentityDbContext> options) =>
        new(options);
}

internal sealed class PostgresIdentityDbContextFactory : ModuleDesignTimeDbContextFactory<PostgresIdentityDbContext>
{
    protected override DatabaseProvider Provider => DatabaseProvider.PostgreSQL;

    protected override string Schema => IdentityDbContext.SchemaName;

    protected override PostgresIdentityDbContext CreateContext(DbContextOptions<PostgresIdentityDbContext> options) =>
        new(options);
}
