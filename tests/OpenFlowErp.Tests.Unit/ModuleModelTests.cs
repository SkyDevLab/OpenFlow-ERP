using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Accounting.Persistence;
using OpenFlowErp.Modules.Catalog.Persistence;
using OpenFlowErp.Modules.Identity.Domain;
using OpenFlowErp.Modules.Identity.Persistence;
using OpenFlowErp.Modules.Inventory.Persistence;
using OpenFlowErp.Modules.Organization.Persistence;
using OpenFlowErp.Modules.Purchasing.Persistence;
using OpenFlowErp.Modules.Sales.Persistence;

namespace OpenFlowErp.Tests.Unit;

/// <summary>
/// Verifies module model conventions and that committed migrations match the current model for both providers.
/// No database connection is opened.
/// </summary>
public sealed class ModuleModelTests
{
    internal static IdentityDbContext CreateContext(DatabaseProvider provider)
    {
        if (provider == DatabaseProvider.Sqlite)
        {
            var sqlite = new DbContextOptionsBuilder<SqliteIdentityDbContext>();
            ModuleDbContextOptions.Configure(sqlite, provider, "Data Source=:memory:", IdentityDbContext.SchemaName);
            return new SqliteIdentityDbContext(sqlite.Options);
        }

        var postgres = new DbContextOptionsBuilder<PostgresIdentityDbContext>();
        ModuleDbContextOptions.Configure(postgres, provider, "Host=localhost;Database=unused", IdentityDbContext.SchemaName);
        return new PostgresIdentityDbContext(postgres.Options);
    }

    [Theory]
    [InlineData(DatabaseProvider.Sqlite)]
    [InlineData(DatabaseProvider.PostgreSQL)]
    public void CommittedMigrations_MatchCurrentModel(DatabaseProvider provider)
    {
        using var context = CreateContext(provider);

        Assert.NotEmpty(context.Database.GetMigrations());
        Assert.False(
            context.Database.HasPendingModelChanges(),
            $"The {provider} Identity model has changes not captured in a migration. Add a migration for this provider.");
    }

    public static TheoryData<string, Func<DbContext>> PostgresModuleContexts() => new()
    {
        { "Accounting", () => CreatePostgresContext<PostgresAccountingDbContext>(AccountingDbContext.SchemaName, o => new PostgresAccountingDbContext(o)) },
        { "Catalog", () => CreatePostgresContext<PostgresCatalogDbContext>(CatalogDbContext.SchemaName, o => new PostgresCatalogDbContext(o)) },
        { "Identity", () => CreatePostgresContext<PostgresIdentityDbContext>(IdentityDbContext.SchemaName, o => new PostgresIdentityDbContext(o)) },
        { "Inventory", () => CreatePostgresContext<PostgresInventoryDbContext>(InventoryDbContext.SchemaName, o => new PostgresInventoryDbContext(o)) },
        { "Organization", () => CreatePostgresContext<PostgresOrganizationDbContext>(OrganizationDbContext.SchemaName, o => new PostgresOrganizationDbContext(o)) },
        { "Purchasing", () => CreatePostgresContext<PostgresPurchasingDbContext>(PurchasingDbContext.SchemaName, o => new PostgresPurchasingDbContext(o)) },
        { "Sales", () => CreatePostgresContext<PostgresSalesDbContext>(SalesDbContext.SchemaName, o => new PostgresSalesDbContext(o)) },
    };

    private static TContext CreatePostgresContext<TContext>(string schemaName, Func<DbContextOptions<TContext>, TContext> factory)
        where TContext : DbContext
    {
        var options = new DbContextOptionsBuilder<TContext>();
        ModuleDbContextOptions.Configure(options, DatabaseProvider.PostgreSQL, "Host=localhost;Database=unused", schemaName);
        return factory(options.Options);
    }

    [Theory]
    [MemberData(nameof(PostgresModuleContexts))]
    public void PostgresCommittedMigrations_MatchCurrentModel(string moduleName, Func<DbContext> contextFactory)
    {
        using var context = contextFactory();

        Assert.NotEmpty(context.Database.GetMigrations());
        Assert.False(
            context.Database.HasPendingModelChanges(),
            $"The PostgreSQL {moduleName} model has changes not captured in a migration. Add a migration for this module.");
    }

    [Fact]
    public void PostgresModel_MapsTablesIntoModuleSchema()
    {
        using var context = CreateContext(DatabaseProvider.PostgreSQL);
        var entity = context.Model.FindEntityType(typeof(UserAccount))!;

        Assert.Equal("identity", entity.GetSchema());
        Assert.Equal("users", entity.GetTableName());
        Assert.Equal("timestamp with time zone", entity.FindProperty(nameof(UserAccount.CreatedAtUtc))!.GetColumnType());
    }

    [Fact]
    public void SqliteModel_PrefixesTablesAndStoresDateTimeOffsetAsUtcTicks()
    {
        using var context = CreateContext(DatabaseProvider.Sqlite);
        var entity = context.Model.FindEntityType(typeof(UserAccount))!;

        Assert.Null(entity.GetSchema());
        Assert.Equal("identity_users", entity.GetTableName());

        foreach (var name in new[] { nameof(UserAccount.CreatedAtUtc), nameof(UserAccount.UpdatedAtUtc) })
        {
            var property = entity.FindProperty(name)!;
            Assert.IsType<UtcTicksDateTimeOffsetConverter>(property.GetTypeMapping().Converter);
            Assert.Equal("INTEGER", property.GetColumnType());
        }

        var index = Assert.Single(entity.GetIndexes());
        Assert.Equal("IX_identity_users_NormalizedEmail", index.GetDatabaseName());
    }

    [Fact]
    public void UtcTicksConverter_RoundTripsAsUtc()
    {
        var converter = new UtcTicksDateTimeOffsetConverter();
        var local = new DateTimeOffset(2026, 3, 1, 10, 30, 0, TimeSpan.FromHours(-7));

        var stored = (long)converter.ConvertToProvider(local)!;
        var restored = (DateTimeOffset)converter.ConvertFromProvider(stored)!;

        Assert.Equal(local.UtcTicks, stored);
        Assert.Equal(local, restored);
        Assert.Equal(TimeSpan.Zero, restored.Offset);
    }

    [Fact]
    public void ModuleDbContext_RejectsEntitiesFromOtherAssemblies()
    {
        var options = new DbContextOptionsBuilder<ForeignEntityContext>();
        ModuleDbContextOptions.Configure(options, DatabaseProvider.Sqlite, "Data Source=:memory:", "foreign");
        using var context = new ForeignEntityContext(options.Options);

        var ex = Assert.Throws<InvalidOperationException>(() => context.Model);
        Assert.Contains(nameof(UserAccount), ex.Message);
    }

    private sealed class ForeignEntityContext(DbContextOptions<ForeignEntityContext> options) : ModuleDbContext(options)
    {
        public override string Schema => "foreign";

        protected override void ConfigureModel(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<UserAccount>().HasKey(u => u.Id);
    }
}
