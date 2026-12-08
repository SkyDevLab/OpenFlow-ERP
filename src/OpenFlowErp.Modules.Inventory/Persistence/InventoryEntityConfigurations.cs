using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenFlowErp.Modules.Inventory.Domain;

namespace OpenFlowErp.Modules.Inventory.Persistence;

internal sealed class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> builder)
    {
        builder.ToTable("warehouses");

        builder.HasKey(w => w.Id);

        builder.Property(w => w.Code)
            .IsRequired()
            .HasMaxLength(32);

        builder.HasIndex(w => w.Code)
            .IsUnique();

        builder.Property(w => w.Name)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(w => w.Description)
            .HasMaxLength(1000);

        builder.Property(w => w.Address)
            .HasMaxLength(500);

        builder.Property(w => w.IsActive)
            .IsRequired();
    }
}

internal sealed class StorageLocationConfiguration : IEntityTypeConfiguration<StorageLocation>
{
    public void Configure(EntityTypeBuilder<StorageLocation> builder)
    {
        builder.ToTable("storage_locations");

        builder.HasKey(l => l.Id);

        builder.Property(l => l.Code)
            .IsRequired()
            .HasMaxLength(32);

        builder.Property(l => l.Name)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(l => l.IsActive)
            .IsRequired();

        builder.HasIndex(l => new { l.WarehouseId, l.Code })
            .IsUnique();

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(l => l.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<StorageLocation>()
            .WithMany()
            .HasForeignKey(l => l.ParentLocationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.ToTable("stock_movements", t =>
            t.HasCheckConstraint(
                "CK_stock_movements_quantity_positive",
                "\"Quantity\" > 0"));

        builder.HasKey(m => m.Id);

        builder.Property(m => m.MovementType)
            .IsRequired();

        builder.Property(m => m.Quantity)
            .IsRequired()
            .HasPrecision(18, 6);

        builder.Property(m => m.ReferenceNumber)
            .HasMaxLength(100);

        builder.Property(m => m.Reason)
            .HasMaxLength(500);

        builder.Property(m => m.OccurredAtUtc)
            .IsRequired();

        builder.Property(m => m.ProductId)
            .IsRequired();

        builder.HasIndex(m => new { m.ProductId, m.WarehouseId, m.OccurredAtUtc });
        builder.HasIndex(m => m.TransferGroupId);

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(m => m.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<StorageLocation>()
            .WithMany()
            .HasForeignKey(m => m.StorageLocationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockBalanceConfiguration : IEntityTypeConfiguration<StockBalance>
{
    public void Configure(EntityTypeBuilder<StockBalance> builder)
    {
        builder.ToTable("stock_balances", t =>
            t.HasCheckConstraint(
                "CK_stock_balances_quantity_non_negative",
                "\"QuantityOnHand\" >= 0"));

        builder.HasKey(b => b.Id);

        builder.Property(b => b.QuantityOnHand)
            .IsRequired()
            .HasPrecision(18, 6);

        builder.Property(b => b.Version)
            .IsRequired()
            .IsConcurrencyToken();

        builder.Property(b => b.ProductId)
            .IsRequired();

        // Enforce uniqueness for both non-null and null StorageLocationId across SQLite and PostgreSQL.
        builder.HasIndex(b => new { b.ProductId, b.WarehouseId, b.StorageLocationId })
            .IsUnique()
            .HasFilter("\"StorageLocationId\" IS NOT NULL");

        builder.HasIndex(b => new { b.ProductId, b.WarehouseId })
            .IsUnique()
            .HasFilter("\"StorageLocationId\" IS NULL");

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(b => b.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<StorageLocation>()
            .WithMany()
            .HasForeignKey(b => b.StorageLocationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockOperationIdempotencyConfiguration : IEntityTypeConfiguration<StockOperationIdempotency>
{
    public void Configure(EntityTypeBuilder<StockOperationIdempotency> builder)
    {
        builder.ToTable("stock_operation_idempotencies");

        builder.HasKey(i => i.Id);

        builder.Property(i => i.IdempotencyKey)
            .IsRequired()
            .HasMaxLength(128);

        builder.HasIndex(i => i.IdempotencyKey)
            .IsUnique();

        builder.Property(i => i.OperationType)
            .IsRequired()
            .HasMaxLength(50);

        builder.Property(i => i.RequestHash)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(i => i.ResponseStatusCode)
            .IsRequired();

        builder.Property(i => i.ResponsePayloadJson)
            .IsRequired();
    }
}

internal sealed class InventoryValuationAccountConfiguration : IEntityTypeConfiguration<InventoryValuationAccount>
{
    public void Configure(EntityTypeBuilder<InventoryValuationAccount> builder)
    {
        builder.ToTable("inventory_valuation_accounts", t =>
        {
            t.HasCheckConstraint(
                "CK_inventory_valuation_accounts_qty_non_negative",
                "\"QuantityOnHand\" >= 0");
            t.HasCheckConstraint(
                "CK_inventory_valuation_accounts_value_non_negative",
                "\"TotalValue\" >= 0");
            t.HasCheckConstraint(
                "CK_inventory_valuation_accounts_avg_cost_non_negative",
                "\"MovingAverageUnitCost\" >= 0");
        });

        builder.HasKey(a => a.Id);

        builder.Property(a => a.ProductId)
            .IsRequired();

        builder.Property(a => a.WarehouseId)
            .IsRequired();

        builder.Property(a => a.ValuationMethod)
            .IsRequired();

        builder.Property(a => a.CurrencyCode)
            .IsRequired()
            .HasMaxLength(3);

        builder.Property(a => a.QuantityOnHand)
            .IsRequired()
            .HasPrecision(18, 6);

        builder.Property(a => a.TotalValue)
            .IsRequired()
            .HasPrecision(18, 4);

        builder.Property(a => a.MovingAverageUnitCost)
            .IsRequired()
            .HasPrecision(18, 6);

        builder.Property(a => a.Version)
            .IsRequired()
            .IsConcurrencyToken();

        builder.HasIndex(a => new { a.ProductId, a.WarehouseId, a.StorageLocationId })
            .IsUnique()
            .HasFilter("\"StorageLocationId\" IS NOT NULL");

        builder.HasIndex(a => new { a.ProductId, a.WarehouseId })
            .IsUnique()
            .HasFilter("\"StorageLocationId\" IS NULL");

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(a => a.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<StorageLocation>()
            .WithMany()
            .HasForeignKey(a => a.StorageLocationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InventoryValuationEntryConfiguration : IEntityTypeConfiguration<InventoryValuationEntry>
{
    public void Configure(EntityTypeBuilder<InventoryValuationEntry> builder)
    {
        builder.ToTable("inventory_valuation_entries", t =>
            t.HasCheckConstraint(
                "CK_inventory_valuation_entries_resulting_non_negative",
                "\"ResultingQuantity\" >= 0 AND \"ResultingInventoryValue\" >= 0 AND \"ResultingMovingAverageUnitCost\" >= 0"));

        builder.HasKey(e => e.Id);

        builder.Property(e => e.ValuationAccountId)
            .IsRequired();

        builder.Property(e => e.ProductId)
            .IsRequired();

        builder.Property(e => e.WarehouseId)
            .IsRequired();

        builder.Property(e => e.SourceStockMovementId)
            .IsRequired();

        builder.HasIndex(e => e.SourceStockMovementId)
            .IsUnique();

        builder.Property(e => e.SourceOperationType)
            .IsRequired();

        builder.Property(e => e.QuantityChange)
            .IsRequired()
            .HasPrecision(18, 6);

        builder.Property(e => e.UnitCost)
            .IsRequired()
            .HasPrecision(18, 6);

        builder.Property(e => e.TotalValueChange)
            .IsRequired()
            .HasPrecision(18, 4);

        builder.Property(e => e.CurrencyCode)
            .IsRequired()
            .HasMaxLength(3);

        builder.Property(e => e.ResultingQuantity)
            .IsRequired()
            .HasPrecision(18, 6);

        builder.Property(e => e.ResultingInventoryValue)
            .IsRequired()
            .HasPrecision(18, 4);

        builder.Property(e => e.ResultingMovingAverageUnitCost)
            .IsRequired()
            .HasPrecision(18, 6);

        builder.Property(e => e.EffectiveDate)
            .IsRequired();

        builder.HasIndex(e => new { e.ValuationAccountId, e.EffectiveDate });
        builder.HasIndex(e => new { e.ProductId, e.WarehouseId, e.EffectiveDate });

        builder.HasOne<InventoryValuationAccount>()
            .WithMany()
            .HasForeignKey(e => e.ValuationAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<InventoryValuationEntry>()
            .WithMany()
            .HasForeignKey(e => e.ReversedValuationEntryId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
