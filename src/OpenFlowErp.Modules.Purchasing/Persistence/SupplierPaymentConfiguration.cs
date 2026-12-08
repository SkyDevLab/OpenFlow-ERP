using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenFlowErp.Modules.Purchasing.Domain;

namespace OpenFlowErp.Modules.Purchasing.Persistence;

internal sealed class SupplierPaymentConfiguration : IEntityTypeConfiguration<SupplierPayment>
{
    public void Configure(EntityTypeBuilder<SupplierPayment> builder)
    {
        builder.ToTable("supplier_payments", t =>
        {
            t.HasCheckConstraint("CK_supplier_payments_amount_positive", "\"Amount\" > 0");
            t.HasCheckConstraint("CK_supplier_payments_allocated_non_negative", "\"AllocatedAmount\" >= 0");
            t.HasCheckConstraint("CK_supplier_payments_unallocated_non_negative", "\"UnallocatedAmount\" >= 0");
        });

        builder.HasKey(p => p.Id);

        builder.Property(p => p.PaymentNumber).IsRequired().HasMaxLength(64);
        builder.HasIndex(p => p.PaymentNumber).IsUnique();

        builder.Property(p => p.SupplierId).IsRequired();
        builder.HasIndex(p => p.SupplierId);

        builder.Property(p => p.SupplierNameSnapshot).IsRequired().HasMaxLength(200);
        builder.Property(p => p.PaymentDate).IsRequired();
        builder.HasIndex(p => p.PaymentDate);

        builder.Property(p => p.CurrencyCode).IsRequired().HasMaxLength(3);
        builder.Property(p => p.PaymentMethod).IsRequired().HasMaxLength(64);
        builder.Property(p => p.ReferenceNumber).HasMaxLength(100);
        builder.Property(p => p.Notes).HasMaxLength(1000);

        builder.Property(p => p.Amount).HasPrecision(18, 4).IsRequired();
        builder.Property(p => p.AllocatedAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(p => p.UnallocatedAmount).HasPrecision(18, 4).IsRequired();

        builder.Property(p => p.CashOrBankAccountCode).IsRequired().HasMaxLength(64);
        builder.Property(p => p.PayableAccountCode).HasMaxLength(64);

        builder.Property(p => p.Status).IsRequired();
        builder.HasIndex(p => p.Status);

        builder.Property(p => p.PostedJournalId);
        builder.Property(p => p.PostedJournalNumber).HasMaxLength(64);
        builder.Property(p => p.PostedAtUtc);

        builder.Property(p => p.ReversedJournalId);
        builder.Property(p => p.ReversedAtUtc);
        builder.Property(p => p.ReversalReason).HasMaxLength(500);

        builder.Property(p => p.IdempotencyKey).HasMaxLength(128);
        builder.HasIndex(p => p.IdempotencyKey)
            .IsUnique()
            .HasFilter("\"IdempotencyKey\" IS NOT NULL");

        builder.Property(p => p.Version).IsRequired().IsConcurrencyToken();

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(p => p.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(p => p.Allocations)
            .WithOne()
            .HasForeignKey(a => a.SupplierPaymentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(p => p.Allocations).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class SupplierPaymentAllocationConfiguration : IEntityTypeConfiguration<SupplierPaymentAllocation>
{
    public void Configure(EntityTypeBuilder<SupplierPaymentAllocation> builder)
    {
        builder.ToTable("supplier_payment_allocations", t =>
        {
            t.HasCheckConstraint("CK_supplier_payment_allocations_amount_positive", "\"AllocatedAmount\" > 0");
        });

        builder.HasKey(a => a.Id);

        builder.Property(a => a.SupplierPaymentId).IsRequired();
        builder.Property(a => a.PurchaseBillId).IsRequired();
        builder.HasIndex(a => new { a.SupplierPaymentId, a.PurchaseBillId }).IsUnique();
        builder.HasIndex(a => a.PurchaseBillId);

        builder.Property(a => a.BillNumberSnapshot).IsRequired().HasMaxLength(64);
        builder.Property(a => a.AllocatedAmount).HasPrecision(18, 4).IsRequired();

        builder.HasOne<PurchaseBill>()
            .WithMany()
            .HasForeignKey(a => a.PurchaseBillId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
