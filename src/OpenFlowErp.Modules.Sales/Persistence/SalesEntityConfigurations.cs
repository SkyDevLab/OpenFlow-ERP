using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenFlowErp.Modules.Sales.Domain;

namespace OpenFlowErp.Modules.Sales.Persistence;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Code).HasMaxLength(50).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Email).HasMaxLength(200);
        builder.Property(x => x.Phone).HasMaxLength(50);
        builder.Property(x => x.TaxId).HasMaxLength(50);
        builder.Property(x => x.BillingAddress).HasMaxLength(500);
        builder.Property(x => x.ShippingAddress).HasMaxLength(500);
        builder.Property(x => x.PaymentTermsDays).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.IsActive).IsRequired();

        builder.HasIndex(x => x.Code).IsUnique();
        builder.HasIndex(x => x.Name);
    }
}

internal sealed class SalesQuotationConfiguration : IEntityTypeConfiguration<SalesQuotation>
{
    public void Configure(EntityTypeBuilder<SalesQuotation> builder)
    {
        builder.ToTable("sales_quotations");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.QuotationNumber).HasMaxLength(50).IsRequired();
        builder.Property(x => x.CustomerNameSnapshot).HasMaxLength(200).IsRequired();
        builder.Property(x => x.CurrencyCode).HasMaxLength(10).IsRequired();
        builder.Property(x => x.Status).HasConversion<int>().IsRequired();
        builder.Property(x => x.Subtotal).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.TaxTotal).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.GrandTotal).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(1000);

        builder.HasIndex(x => x.QuotationNumber).IsUnique();
        builder.HasIndex(x => x.CustomerId);
        builder.HasIndex(x => x.Status);

        builder.HasMany(x => x.Lines)
            .WithOne()
            .HasForeignKey(x => x.QuotationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class SalesQuotationLineConfiguration : IEntityTypeConfiguration<SalesQuotationLine>
{
    public void Configure(EntityTypeBuilder<SalesQuotationLine> builder)
    {
        builder.ToTable("sales_quotation_lines");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ProductSkuSnapshot).HasMaxLength(100).IsRequired();
        builder.Property(x => x.ProductNameSnapshot).HasMaxLength(200).IsRequired();
        builder.Property(x => x.UnitAbbreviationSnapshot).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Quantity).HasPrecision(18, 6).IsRequired();
        builder.Property(x => x.UnitPrice).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.TaxRatePercent).HasPrecision(9, 4).IsRequired();
        builder.Property(x => x.LineSubtotal).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.TaxAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.LineTotal).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(500);

        builder.HasIndex(x => new { x.QuotationId, x.LineNumber }).IsUnique();
    }
}

internal sealed class SalesOrderConfiguration : IEntityTypeConfiguration<SalesOrder>
{
    public void Configure(EntityTypeBuilder<SalesOrder> builder)
    {
        builder.ToTable("sales_orders");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.OrderNumber).HasMaxLength(50).IsRequired();
        builder.Property(x => x.CustomerNameSnapshot).HasMaxLength(200).IsRequired();
        builder.Property(x => x.CurrencyCode).HasMaxLength(10).IsRequired();
        builder.Property(x => x.Status).HasConversion<int>().IsRequired();
        builder.Property(x => x.Subtotal).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.TaxTotal).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.GrandTotal).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(1000);

        builder.HasIndex(x => x.OrderNumber).IsUnique();
        builder.HasIndex(x => x.CustomerId);
        builder.HasIndex(x => x.SourceQuotationId);
        builder.HasIndex(x => x.Status);

        builder.HasMany(x => x.Lines)
            .WithOne()
            .HasForeignKey(x => x.SalesOrderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.Deliveries)
            .WithOne()
            .HasForeignKey(x => x.SalesOrderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(x => x.Deliveries).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class SalesOrderLineConfiguration : IEntityTypeConfiguration<SalesOrderLine>
{
    public void Configure(EntityTypeBuilder<SalesOrderLine> builder)
    {
        builder.ToTable("sales_order_lines");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ProductSkuSnapshot).HasMaxLength(100).IsRequired();
        builder.Property(x => x.ProductNameSnapshot).HasMaxLength(200).IsRequired();
        builder.Property(x => x.UnitAbbreviationSnapshot).HasMaxLength(20).IsRequired();
        builder.Property(x => x.QuantityOrdered).HasPrecision(18, 6).IsRequired();
        builder.Property(x => x.QuantityDelivered).HasPrecision(18, 6).IsRequired();
        builder.Property(x => x.UnitPrice).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.TaxRatePercent).HasPrecision(9, 4).IsRequired();
        builder.Property(x => x.LineSubtotal).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.TaxAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.LineTotal).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(500);

        builder.HasIndex(x => new { x.SalesOrderId, x.LineNumber }).IsUnique();
    }
}

internal sealed class SalesDeliveryNoteConfiguration : IEntityTypeConfiguration<SalesDeliveryNote>
{
    public void Configure(EntityTypeBuilder<SalesDeliveryNote> builder)
    {
        builder.ToTable("sales_delivery_notes");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.DeliveryNumber).HasMaxLength(50).IsRequired();
        builder.Property(x => x.ReferenceNumber).HasMaxLength(100);
        builder.Property(x => x.Notes).HasMaxLength(1000);

        builder.HasIndex(x => x.DeliveryNumber).IsUnique();

        builder.Property(x => x.IdempotencyKey).HasMaxLength(128);
        builder.HasIndex(x => new { x.SalesOrderId, x.IdempotencyKey }).IsUnique();
        builder.HasIndex(x => x.SalesOrderId);

        builder.HasMany(x => x.Lines)
            .WithOne()
            .HasForeignKey(x => x.DeliveryNoteId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class SalesDeliveryNoteLineConfiguration : IEntityTypeConfiguration<SalesDeliveryNoteLine>
{
    public void Configure(EntityTypeBuilder<SalesDeliveryNoteLine> builder)
    {
        builder.ToTable("sales_delivery_note_lines");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.QuantityDelivered).HasPrecision(18, 6).IsRequired();
        builder.Property(x => x.UnitCost).HasPrecision(18, 6);
        builder.Property(x => x.TotalCogs).HasPrecision(18, 4);

        builder.HasIndex(x => x.DeliveryNoteId);
        builder.HasIndex(x => x.SalesOrderLineId);
    }
}
