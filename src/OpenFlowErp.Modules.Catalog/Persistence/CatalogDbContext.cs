using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Catalog.Domain;

namespace OpenFlowErp.Modules.Catalog.Persistence;

internal abstract class CatalogDbContext : ModuleDbContext
{
    public const string SchemaName = "catalog";

    protected CatalogDbContext(DbContextOptions options)
        : base(options)
    {
    }

    public override string Schema => SchemaName;

    public DbSet<Product> Products => Set<Product>();

    public DbSet<ProductCategory> Categories => Set<ProductCategory>();

    public DbSet<UnitOfMeasure> UnitsOfMeasure => Set<UnitOfMeasure>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(CatalogDbContext).Assembly,
            type => type.Namespace == typeof(CatalogDbContext).Namespace);
    }
}

internal sealed class SqliteCatalogDbContext : CatalogDbContext
{
    public SqliteCatalogDbContext(DbContextOptions<SqliteCatalogDbContext> options)
        : base(options)
    {
    }
}

internal sealed class PostgresCatalogDbContext : CatalogDbContext
{
    public PostgresCatalogDbContext(DbContextOptions<PostgresCatalogDbContext> options)
        : base(options)
    {
    }
}
