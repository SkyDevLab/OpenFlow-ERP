using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenFlowErp.Modules.Purchasing.Domain;

namespace OpenFlowErp.Modules.Purchasing.Persistence;

internal sealed class PurchaseBillConfiguration : IEntityTypeConfiguration<PurchaseBill>
{
    public void Configure(EntityTypeBuilder<PurchaseBill> builder)
    {
        builder.ToTable("purchase_bills", t =>
        {
            t.HasCheckConstraint("CK_purchase_bills_grand_total_non_negative", "\"GrandTotal\" >= 0");
            t.HasCheckConstraint("CK_purchase_bills_paid_amount_non_negative", "\"PaidAmount\" >= 0");
        });

        builder.HasKey(b => b.Id);

        builder.Property(b => b.BillNumber).IsRequired().HasMaxLength(64);
        builder.HasIndex(b => b.BillNumber).IsUnique();

        builder.Property(b => b.SupplierId).IsRequired();
        builder.HasIndex(b => b.SupplierId);

        builder.Property(b => b.SupplierName).IsRequired().HasMaxLength(200);

        builder.Property(b => b.PurchaseOrderId);
        builder.HasIndex(b => b.PurchaseOrderId);

        builder.Property(b => b.GoodsReceiptId);
        builder.HasIndex(b => b.GoodsReceiptId);

        builder.Property(b => b.SupplierInvoiceNumber).IsRequired().HasMaxLength(100);
        builder.HasIndex(b => new { b.SupplierId, b.SupplierInvoiceNumber })
            .IsUnique()
            .HasFilter("\"Status\" <> 7");

        builder.Property(b => b.BillDate).IsRequired();
        builder.Property(b => b.DueDate).IsRequired();
        builder.Property(b => b.CurrencyCode).IsRequired().HasMaxLength(3);
        builder.Property(b => b.Notes).HasMaxLength(1000);
        builder.Property(b => b.PayableAccountCode).HasMaxLength(64);
        builder.Property(b => b.TaxAccountCode).HasMaxLength(64);

        builder.Property(b => b.Status).IsRequired();
        builder.HasIndex(b => b.Status);

        builder.Property(b => b.Subtotal).HasPrecision(18, 4).IsRequired();
        builder.Property(b => b.DiscountTotal).HasPrecision(18, 4).IsRequired();
        builder.Property(b => b.TaxTotal).HasPrecision(18, 4).IsRequired();
        builder.Property(b => b.GrandTotal).HasPrecision(18, 4).IsRequired();
        builder.Property(b => b.PaidAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(b => b.OutstandingAmount).HasPrecision(18, 4).IsRequired();

        builder.Property(b => b.PostedJournalId);
        builder.Property(b => b.PostedJournalNumber).HasMaxLength(64);
        builder.Property(b => b.PostedAtUtc);
        builder.Property(b => b.SubmittedAtUtc);
        builder.Property(b => b.CancelledAtUtc);
        builder.Property(b => b.Version).IsRequired().IsConcurrencyToken();

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(b => b.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PurchaseOrder>()
            .WithMany()
            .HasForeignKey(b => b.PurchaseOrderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<GoodsReceipt>()
            .WithMany()
            .HasForeignKey(b => b.GoodsReceiptId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(b => b.Lines)
            .WithOne()
            .HasForeignKey(l => l.PurchaseBillId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(b => b.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class PurchaseBillLineConfiguration : IEntityTypeConfiguration<PurchaseBillLine>
{
    public void Configure(EntityTypeBuilder<PurchaseBillLine> builder)
    {
        builder.ToTable("purchase_bill_lines", t =>
        {
            t.HasCheckConstraint("CK_purchase_bill_lines_qty_positive", "\"Quantity\" > 0");
            t.HasCheckConstraint("CK_purchase_bill_lines_price_non_negative", "\"UnitPrice\" >= 0");
        });

        builder.HasKey(l => l.Id);

        builder.Property(l => l.PurchaseBillId).IsRequired();
        builder.Property(l => l.LineNumber).IsRequired();
        builder.HasIndex(l => new { l.PurchaseBillId, l.LineNumber }).IsUnique();

        builder.Property(l => l.PurchaseOrderLineId);
        builder.HasIndex(l => l.PurchaseOrderLineId);

        builder.Property(l => l.GoodsReceiptLineId);
        builder.HasIndex(l => l.GoodsReceiptLineId);

        builder.Property(l => l.ProductId).IsRequired();
        builder.Property(l => l.ProductSku).IsRequired().HasMaxLength(64);
        builder.Property(l => l.ProductName).IsRequired().HasMaxLength(200);
        builder.Property(l => l.UnitAbbreviation).IsRequired().HasMaxLength(32);

        builder.Property(l => l.Quantity).HasPrecision(18, 6).IsRequired();
        builder.Property(l => l.UnitPrice).HasPrecision(18, 6).IsRequired();
        builder.Property(l => l.DiscountAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(l => l.TaxRatePercent).HasPrecision(8, 4).IsRequired();
        builder.Property(l => l.LineSubtotal).HasPrecision(18, 4).IsRequired();
        builder.Property(l => l.TaxAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(l => l.LineTotal).HasPrecision(18, 4).IsRequired();
        builder.Property(l => l.ExpenseAccountCode).IsRequired().HasMaxLength(64);

        builder.HasOne<PurchaseOrderLine>()
            .WithMany()
            .HasForeignKey(l => l.PurchaseOrderLineId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<GoodsReceiptLine>()
            .WithMany()
            .HasForeignKey(l => l.GoodsReceiptLineId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
