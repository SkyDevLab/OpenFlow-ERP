using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenFlowErp.Modules.Purchasing.Domain;

namespace OpenFlowErp.Modules.Purchasing.Persistence;

internal sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> builder)
    {
        builder.ToTable("suppliers");

        builder.HasKey(s => s.Id);

        builder.Property(s => s.Code).IsRequired().HasMaxLength(32);
        builder.HasIndex(s => s.Code).IsUnique();

        builder.Property(s => s.Name).IsRequired().HasMaxLength(200);
        builder.Property(s => s.ContactName).HasMaxLength(150);
        builder.Property(s => s.Email).HasMaxLength(256);
        builder.Property(s => s.Phone).HasMaxLength(50);
        builder.Property(s => s.TaxId).HasMaxLength(64);
        builder.Property(s => s.Address).HasMaxLength(500);
        builder.Property(s => s.PaymentTermsDays).IsRequired();
        builder.Property(s => s.CurrencyCode).IsRequired().HasMaxLength(3);
        builder.Property(s => s.IsActive).IsRequired();
        builder.Property(s => s.Notes).HasMaxLength(1000);
        builder.Property(s => s.Version).IsRequired().IsConcurrencyToken();
    }
}

internal sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> builder)
    {
        builder.ToTable("purchase_orders");

        builder.HasKey(o => o.Id);

        builder.Property(o => o.OrderNumber).IsRequired().HasMaxLength(64);
        builder.HasIndex(o => o.OrderNumber).IsUnique();

        builder.Property(o => o.SupplierId).IsRequired();
        builder.HasIndex(o => o.SupplierId);

        builder.Property(o => o.SupplierName).IsRequired().HasMaxLength(200);
        builder.Property(o => o.Status).IsRequired();
        builder.HasIndex(o => o.Status);

        builder.Property(o => o.OrderDate).IsRequired();
        builder.Property(o => o.ExpectedDate);
        builder.Property(o => o.CurrencyCode).IsRequired().HasMaxLength(3);
        builder.Property(o => o.ReferenceNumber).HasMaxLength(100);
        builder.Property(o => o.Notes).HasMaxLength(1000);

        builder.Property(o => o.Subtotal).HasPrecision(18, 4).IsRequired();
        builder.Property(o => o.TaxTotal).HasPrecision(18, 4).IsRequired();
        builder.Property(o => o.GrandTotal).HasPrecision(18, 4).IsRequired();
        builder.Property(o => o.Version).IsRequired().IsConcurrencyToken();

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(o => o.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(o => o.Lines)
            .WithOne()
            .HasForeignKey(l => l.PurchaseOrderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(o => o.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(o => o.Receipts)
            .WithOne()
            .HasForeignKey(r => r.PurchaseOrderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(o => o.Receipts).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class PurchaseOrderLineConfiguration : IEntityTypeConfiguration<PurchaseOrderLine>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderLine> builder)
    {
        builder.ToTable("purchase_order_lines", t =>
        {
            t.HasCheckConstraint("CK_po_lines_ordered_qty_positive", "\"OrderedQuantity\" > 0");
            t.HasCheckConstraint("CK_po_lines_received_qty_non_negative", "\"ReceivedQuantity\" >= 0");
            t.HasCheckConstraint("CK_po_lines_billed_qty_non_negative", "\"BilledQuantity\" >= 0");
        });

        builder.HasKey(l => l.Id);

        builder.Property(l => l.PurchaseOrderId).IsRequired();
        builder.Property(l => l.LineNumber).IsRequired();
        builder.HasIndex(l => new { l.PurchaseOrderId, l.LineNumber }).IsUnique();

        builder.Property(l => l.ProductId).IsRequired();
        builder.Property(l => l.ProductSku).IsRequired().HasMaxLength(64);
        builder.Property(l => l.ProductName).IsRequired().HasMaxLength(200);
        builder.Property(l => l.UnitAbbreviation).IsRequired().HasMaxLength(32);

        builder.Property(l => l.OrderedQuantity).HasPrecision(18, 4).IsRequired();
        builder.Property(l => l.ReceivedQuantity).HasPrecision(18, 4).IsRequired();
        builder.Property(l => l.BilledQuantity).HasPrecision(18, 4).IsRequired();
        builder.Property(l => l.UnitPrice).HasPrecision(18, 4).IsRequired();
        builder.Property(l => l.TaxRatePercent).HasPrecision(8, 4).IsRequired();
        builder.Property(l => l.LineSubtotal).HasPrecision(18, 4).IsRequired();
        builder.Property(l => l.TaxAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(l => l.LineTotal).HasPrecision(18, 4).IsRequired();
        builder.Property(l => l.Notes).HasMaxLength(500);
    }
}

internal sealed class GoodsReceiptConfiguration : IEntityTypeConfiguration<GoodsReceipt>
{
    public void Configure(EntityTypeBuilder<GoodsReceipt> builder)
    {
        builder.ToTable("goods_receipts");

        builder.HasKey(r => r.Id);

        builder.Property(r => r.ReceiptNumber).IsRequired().HasMaxLength(64);
        builder.HasIndex(r => r.ReceiptNumber).IsUnique();

        builder.Property(r => r.IdempotencyKey).HasMaxLength(128);
        builder.HasIndex(r => new { r.PurchaseOrderId, r.IdempotencyKey }).IsUnique();

        builder.Property(r => r.PurchaseOrderId).IsRequired();
        builder.HasIndex(r => r.PurchaseOrderId);

        builder.Property(r => r.WarehouseId).IsRequired();
        builder.Property(r => r.StorageLocationId);
        builder.Property(r => r.ReceiptDate).IsRequired();
        builder.Property(r => r.ReferenceNumber).HasMaxLength(100);
        builder.Property(r => r.Notes).HasMaxLength(1000);
        builder.Property(r => r.ReceivedAtUtc).IsRequired();

        builder.HasMany(r => r.Lines)
            .WithOne()
            .HasForeignKey(l => l.GoodsReceiptId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(r => r.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class GoodsReceiptLineConfiguration : IEntityTypeConfiguration<GoodsReceiptLine>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptLine> builder)
    {
        builder.ToTable("goods_receipt_lines", t =>
            t.HasCheckConstraint("CK_grn_lines_qty_positive", "\"QuantityReceived\" > 0"));

        builder.HasKey(l => l.Id);

        builder.Property(l => l.GoodsReceiptId).IsRequired();
        builder.Property(l => l.PurchaseOrderLineId).IsRequired();
        builder.Property(l => l.ProductId).IsRequired();
        builder.Property(l => l.ProductSku).IsRequired().HasMaxLength(64);
        builder.Property(l => l.ProductName).IsRequired().HasMaxLength(200);
        builder.Property(l => l.UnitAbbreviation).IsRequired().HasMaxLength(32);

        builder.Property(l => l.QuantityReceived).HasPrecision(18, 4).IsRequired();
        builder.Property(l => l.UnitCost).HasPrecision(18, 4).IsRequired();
        builder.Property(l => l.InventoryMovementId);
        builder.Property(l => l.BalanceOnHand).HasPrecision(18, 4);
        builder.Property(l => l.TotalValueChange).HasPrecision(18, 4);
    }
}
