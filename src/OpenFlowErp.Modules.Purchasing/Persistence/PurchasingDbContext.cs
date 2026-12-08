using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Purchasing.Domain;

namespace OpenFlowErp.Modules.Purchasing.Persistence;

internal abstract class PurchasingDbContext : ModuleDbContext
{
    public const string SchemaName = "purchasing";

    protected PurchasingDbContext(DbContextOptions options)
        : base(options)
    {
    }

    public override string Schema => SchemaName;

    public DbSet<Supplier> Suppliers => Set<Supplier>();

    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();

    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();

    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();

    public DbSet<GoodsReceiptLine> GoodsReceiptLines => Set<GoodsReceiptLine>();

    public DbSet<PurchaseBill> PurchaseBills => Set<PurchaseBill>();

    public DbSet<PurchaseBillLine> PurchaseBillLines => Set<PurchaseBillLine>();

    public DbSet<SupplierPayment> SupplierPayments => Set<SupplierPayment>();

    public DbSet<SupplierPaymentAllocation> SupplierPaymentAllocations => Set<SupplierPaymentAllocation>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(PurchasingDbContext).Assembly,
            type => type.Namespace == typeof(PurchasingDbContext).Namespace);
    }
}

internal sealed class PostgresPurchasingDbContext : PurchasingDbContext
{
    public PostgresPurchasingDbContext(DbContextOptions<PostgresPurchasingDbContext> options)
        : base(options)
    {
    }
}
