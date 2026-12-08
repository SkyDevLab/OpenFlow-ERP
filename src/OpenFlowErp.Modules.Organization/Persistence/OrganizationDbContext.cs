using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Organization.Domain;

namespace OpenFlowErp.Modules.Organization.Persistence;

internal abstract class OrganizationDbContext : ModuleDbContext
{
    public const string SchemaName = "organization";

    protected OrganizationDbContext(DbContextOptions options)
        : base(options)
    {
    }

    public override string Schema => SchemaName;

    public DbSet<CompanyProfile> CompanyProfiles => Set<CompanyProfile>();

    public DbSet<CompanySettings> CompanySettings => Set<CompanySettings>();

    public DbSet<FiscalYear> FiscalYears => Set<FiscalYear>();

    public DbSet<FiscalPeriod> FiscalPeriods => Set<FiscalPeriod>();

    public DbSet<NumberSequence> NumberSequences => Set<NumberSequence>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(OrganizationDbContext).Assembly,
            type => type.Namespace == typeof(OrganizationDbContext).Namespace);
    }
}

internal sealed class PostgresOrganizationDbContext : OrganizationDbContext
{
    public PostgresOrganizationDbContext(DbContextOptions<PostgresOrganizationDbContext> options)
        : base(options)
    {
    }
}
