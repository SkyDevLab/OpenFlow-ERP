using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Inventory.Domain;

namespace OpenFlowErp.Modules.Inventory.Persistence;

/// <summary>
/// Inventory module-owned DbContext. Internal so other modules cannot reach Inventory tables directly.
/// Tables: PostgreSQL schema <c>inventory</c>; SQLite prefix <c>inventory_</c>.
/// </summary>
internal abstract class InventoryDbContext : ModuleDbContext
{
    public const string SchemaName = "inventory";

    protected InventoryDbContext(DbContextOptions options)
        : base(options)
    {
    }

    public override string Schema => SchemaName;

    public DbSet<Warehouse> Warehouses => Set<Warehouse>();

    public DbSet<StorageLocation> StorageLocations => Set<StorageLocation>();

    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    public DbSet<StockBalance> StockBalances => Set<StockBalance>();

    public DbSet<StockOperationIdempotency> IdempotencyRecords => Set<StockOperationIdempotency>();

    public DbSet<InventoryValuationAccount> ValuationAccounts => Set<InventoryValuationAccount>();

    public DbSet<InventoryValuationEntry> ValuationEntries => Set<InventoryValuationEntry>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnsureAppendOnlyValuationLedger();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        EnsureAppendOnlyValuationLedger();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void EnsureAppendOnlyValuationLedger()
    {
        foreach (var entry in ChangeTracker.Entries<InventoryValuationEntry>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InventoryDomainException(
                    "Historical inventory valuation entries are immutable and cannot be modified or deleted.",
                    InventoryErrorKind.Conflict);
            }
        }
    }

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(InventoryDbContext).Assembly,
            type => type.Namespace == typeof(InventoryDbContext).Namespace);

        if (Provider == DatabaseProvider.Sqlite)
        {
            // SQLite stores decimal as TEXT; cast to REAL in CHECK constraints so negative decimal strings cannot bypass them.
            modelBuilder.Entity<StockMovement>().ToTable(t =>
                t.HasCheckConstraint(
                    "CK_stock_movements_quantity_positive",
                    "CAST(\"Quantity\" AS REAL) > 0"));

            modelBuilder.Entity<StockBalance>().ToTable(t =>
                t.HasCheckConstraint(
                    "CK_stock_balances_quantity_non_negative",
                    "CAST(\"QuantityOnHand\" AS REAL) >= 0"));

            modelBuilder.Entity<InventoryValuationAccount>().ToTable(t =>
            {
                t.HasCheckConstraint(
                    "CK_inventory_valuation_accounts_qty_non_negative",
                    "CAST(\"QuantityOnHand\" AS REAL) >= 0");
                t.HasCheckConstraint(
                    "CK_inventory_valuation_accounts_value_non_negative",
                    "CAST(\"TotalValue\" AS REAL) >= 0");
                t.HasCheckConstraint(
                    "CK_inventory_valuation_accounts_avg_cost_non_negative",
                    "CAST(\"MovingAverageUnitCost\" AS REAL) >= 0");
            });

            modelBuilder.Entity<InventoryValuationEntry>().ToTable(t =>
                t.HasCheckConstraint(
                    "CK_inventory_valuation_entries_resulting_non_negative",
                    "CAST(\"ResultingQuantity\" AS REAL) >= 0 AND CAST(\"ResultingInventoryValue\" AS REAL) >= 0 AND CAST(\"ResultingMovingAverageUnitCost\" AS REAL) >= 0"));
        }
    }
}

/// <summary>
/// SQLite Inventory context; owns migrations in <c>Persistence/Migrations/Sqlite</c>.
/// </summary>
internal sealed class SqliteInventoryDbContext : InventoryDbContext
{
    public SqliteInventoryDbContext(DbContextOptions<SqliteInventoryDbContext> options)
        : base(options)
    {
    }
}

/// <summary>
/// PostgreSQL Inventory context; owns migrations in <c>Persistence/Migrations/Postgres</c>.
/// </summary>
internal sealed class PostgresInventoryDbContext : InventoryDbContext
{
    public PostgresInventoryDbContext(DbContextOptions<PostgresInventoryDbContext> options)
        : base(options)
    {
    }
}
