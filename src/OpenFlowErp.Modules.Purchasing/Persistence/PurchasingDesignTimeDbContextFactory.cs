using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;

namespace OpenFlowErp.Modules.Purchasing.Persistence;

internal sealed class PostgresPurchasingDesignTimeFactory
    : ModuleDesignTimeDbContextFactory<PostgresPurchasingDbContext>
{
    protected override DatabaseProvider Provider => DatabaseProvider.PostgreSQL;

    protected override string Schema => PurchasingDbContext.SchemaName;

    protected override PostgresPurchasingDbContext CreateContext(
        Microsoft.EntityFrameworkCore.DbContextOptions<PostgresPurchasingDbContext> options) =>
        new(options);
}
