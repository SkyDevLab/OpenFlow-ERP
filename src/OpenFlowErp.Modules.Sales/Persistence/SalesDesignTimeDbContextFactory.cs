using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;

namespace OpenFlowErp.Modules.Sales.Persistence;

internal sealed class PostgresSalesDesignTimeFactory
    : ModuleDesignTimeDbContextFactory<PostgresSalesDbContext>
{
    protected override DatabaseProvider Provider => DatabaseProvider.PostgreSQL;

    protected override string Schema => SalesDbContext.SchemaName;

    protected override PostgresSalesDbContext CreateContext(DbContextOptions<PostgresSalesDbContext> options) =>
        new(options);
}
