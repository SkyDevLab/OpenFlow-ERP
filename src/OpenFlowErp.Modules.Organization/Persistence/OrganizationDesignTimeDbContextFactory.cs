using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;

namespace OpenFlowErp.Modules.Organization.Persistence;

internal sealed class PostgresOrganizationDesignTimeFactory
    : ModuleDesignTimeDbContextFactory<PostgresOrganizationDbContext>
{
    protected override DatabaseProvider Provider => DatabaseProvider.PostgreSQL;

    protected override string Schema => OrganizationDbContext.SchemaName;

    protected override PostgresOrganizationDbContext CreateContext(
        Microsoft.EntityFrameworkCore.DbContextOptions<PostgresOrganizationDbContext> options) =>
        new(options);
}
