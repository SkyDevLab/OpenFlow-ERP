using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Sales.Domain;

namespace OpenFlowErp.Modules.Sales.Persistence;

internal abstract class SalesDbContext : ModuleDbContext
{
    public const string SchemaName = "sales";

    protected SalesDbContext(DbContextOptions options)
        : base(options)
    {
    }

    public override string Schema => SchemaName;

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<SalesQuotation> Quotations => Set<SalesQuotation>();

    public DbSet<SalesQuotationLine> QuotationLines => Set<SalesQuotationLine>();

    public DbSet<SalesOrder> SalesOrders => Set<SalesOrder>();

    public DbSet<SalesOrderLine> SalesOrderLines => Set<SalesOrderLine>();

    public DbSet<SalesDeliveryNote> DeliveryNotes => Set<SalesDeliveryNote>();

    public DbSet<SalesDeliveryNoteLine> DeliveryNoteLines => Set<SalesDeliveryNoteLine>();

    public DbSet<SalesInvoice> SalesInvoices => Set<SalesInvoice>();

    public DbSet<SalesInvoiceLine> SalesInvoiceLines => Set<SalesInvoiceLine>();

    public DbSet<CustomerPayment> CustomerPayments => Set<CustomerPayment>();

    public DbSet<CustomerPaymentAllocation> CustomerPaymentAllocations => Set<CustomerPaymentAllocation>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(SalesDbContext).Assembly,
            type => type.Namespace == typeof(SalesDbContext).Namespace);
    }
}

internal sealed class PostgresSalesDbContext : SalesDbContext
{
    public PostgresSalesDbContext(DbContextOptions<PostgresSalesDbContext> options)
        : base(options)
    {
    }
}
