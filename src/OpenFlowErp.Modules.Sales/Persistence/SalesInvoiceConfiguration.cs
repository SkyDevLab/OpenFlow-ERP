using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenFlowErp.Modules.Sales.Domain;

namespace OpenFlowErp.Modules.Sales.Persistence;

internal sealed class SalesInvoiceConfiguration : IEntityTypeConfiguration<SalesInvoice>
{
    public void Configure(EntityTypeBuilder<SalesInvoice> builder)
    {
        builder.ToTable("sales_invoices");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.InvoiceNumber).HasMaxLength(50).IsRequired();
        builder.Property(x => x.CustomerNameSnapshot).HasMaxLength(200).IsRequired();
        builder.Property(x => x.CurrencyCode).HasMaxLength(10).IsRequired();
        builder.Property(x => x.ReferenceNumber).HasMaxLength(100);
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.ReceivableAccountCode).HasMaxLength(50);
        builder.Property(x => x.TaxAccountCode).HasMaxLength(50);
        builder.Property(x => x.Status).HasConversion<int>().IsRequired();
        builder.Property(x => x.Subtotal).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.DiscountTotal).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.TaxTotal).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.GrandTotal).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.PaidAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.OutstandingAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.PostedJournalNumber).HasMaxLength(50);
        builder.Property(x => x.Version).IsConcurrencyToken().IsRequired();

        builder.HasIndex(x => x.InvoiceNumber).IsUnique();
        builder.HasIndex(x => x.CustomerId);
        builder.HasIndex(x => x.SalesOrderId);
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => x.DueDate);

        builder.HasMany(x => x.Lines)
            .WithOne()
            .HasForeignKey(x => x.SalesInvoiceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class SalesInvoiceLineConfiguration : IEntityTypeConfiguration<SalesInvoiceLine>
{
    public void Configure(EntityTypeBuilder<SalesInvoiceLine> builder)
    {
        builder.ToTable("sales_invoice_lines");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ProductSku).HasMaxLength(100).IsRequired();
        builder.Property(x => x.ProductName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.UnitAbbreviation).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Quantity).HasPrecision(18, 6).IsRequired();
        builder.Property(x => x.UnitPrice).HasPrecision(18, 6).IsRequired();
        builder.Property(x => x.DiscountAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.TaxRatePercent).HasPrecision(9, 4).IsRequired();
        builder.Property(x => x.LineSubtotal).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.TaxAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.LineTotal).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.RevenueAccountCode).HasMaxLength(50).IsRequired();

        builder.HasIndex(x => new { x.SalesInvoiceId, x.LineNumber }).IsUnique();
        builder.HasIndex(x => x.SalesOrderLineId);
    }
}
