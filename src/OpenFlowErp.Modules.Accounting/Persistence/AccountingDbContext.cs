using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Accounting.Domain;

namespace OpenFlowErp.Modules.Accounting.Persistence;

internal abstract class AccountingDbContext : ModuleDbContext
{
    public const string SchemaName = "accounting";

    protected AccountingDbContext(DbContextOptions options)
        : base(options)
    {
    }

    public override string Schema => SchemaName;

    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();

    public DbSet<JournalEntryLine> JournalEntryLines => Set<JournalEntryLine>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(AccountingDbContext).Assembly,
            type => type.Namespace == typeof(AccountingDbContext).Namespace);
    }
}

internal sealed class PostgresAccountingDbContext : AccountingDbContext
{
    public PostgresAccountingDbContext(DbContextOptions<PostgresAccountingDbContext> options)
        : base(options)
    {
    }
}

internal sealed class PostgresAccountingDesignTimeFactory
    : ModuleDesignTimeDbContextFactory<PostgresAccountingDbContext>
{
    protected override DatabaseProvider Provider => DatabaseProvider.PostgreSQL;

    protected override string Schema => AccountingDbContext.SchemaName;

    protected override PostgresAccountingDbContext CreateContext(
        DbContextOptions<PostgresAccountingDbContext> options) => new(options);
}
