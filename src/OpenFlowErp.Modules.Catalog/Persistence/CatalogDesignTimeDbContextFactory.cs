using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;

namespace OpenFlowErp.Modules.Catalog.Persistence;

internal sealed class SqliteCatalogDesignTimeFactory
    : ModuleDesignTimeDbContextFactory<SqliteCatalogDbContext>
{
    protected override DatabaseProvider Provider => DatabaseProvider.Sqlite;

    protected override string Schema => CatalogDbContext.SchemaName;

    protected override SqliteCatalogDbContext CreateContext(DbContextOptions<SqliteCatalogDbContext> options) =>
        new(options);
}

internal sealed class PostgresCatalogDesignTimeFactory
    : ModuleDesignTimeDbContextFactory<PostgresCatalogDbContext>
{
    protected override DatabaseProvider Provider => DatabaseProvider.PostgreSQL;

    protected override string Schema => CatalogDbContext.SchemaName;

    protected override PostgresCatalogDbContext CreateContext(DbContextOptions<PostgresCatalogDbContext> options) =>
        new(options);
}
