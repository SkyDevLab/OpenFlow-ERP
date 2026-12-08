using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenFlowErp.Modules.Sales.Domain;

namespace OpenFlowErp.Modules.Sales.Persistence;

internal sealed class CustomerPaymentConfiguration : IEntityTypeConfiguration<CustomerPayment>
{
    public void Configure(EntityTypeBuilder<CustomerPayment> builder)
    {
        builder.ToTable("customer_payments");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.PaymentNumber).HasMaxLength(50).IsRequired();
        builder.Property(x => x.CustomerNameSnapshot).HasMaxLength(200).IsRequired();
        builder.Property(x => x.CurrencyCode).HasMaxLength(10).IsRequired();
        builder.Property(x => x.PaymentMethod).HasMaxLength(50).IsRequired();
        builder.Property(x => x.ReferenceNumber).HasMaxLength(100);
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.Amount).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.AllocatedAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.UnallocatedAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.CashOrBankAccountCode).HasMaxLength(50).IsRequired();
        builder.Property(x => x.ReceivableAccountCode).HasMaxLength(50);
        builder.Property(x => x.Status).HasConversion<int>().IsRequired();
        builder.Property(x => x.PostedJournalNumber).HasMaxLength(50);
        builder.Property(x => x.ReversalReason).HasMaxLength(500);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(128);
        builder.Property(x => x.Version).IsConcurrencyToken().IsRequired();

        builder.HasIndex(x => x.PaymentNumber).IsUnique();
        builder.HasIndex(x => x.IdempotencyKey).IsUnique().HasFilter("\"IdempotencyKey\" IS NOT NULL");
        builder.HasIndex(x => x.CustomerId);
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => x.PaymentDate);

        builder.HasMany(x => x.Allocations)
            .WithOne()
            .HasForeignKey(x => x.CustomerPaymentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Allocations).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class CustomerPaymentAllocationConfiguration : IEntityTypeConfiguration<CustomerPaymentAllocation>
{
    public void Configure(EntityTypeBuilder<CustomerPaymentAllocation> builder)
    {
        builder.ToTable("customer_payment_allocations");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.InvoiceNumberSnapshot).HasMaxLength(50).IsRequired();
        builder.Property(x => x.AllocatedAmount).HasPrecision(18, 4).IsRequired();

        builder.HasIndex(x => new { x.CustomerPaymentId, x.SalesInvoiceId }).IsUnique();
        builder.HasIndex(x => x.SalesInvoiceId);
    }
}
