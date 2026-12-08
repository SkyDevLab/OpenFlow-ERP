using OpenFlowErp.Core.Security;

namespace OpenFlowErp.Modules.Sales;

public static class SalesPermissions
{
    public const string ModuleName = "sales";

    public const string CustomersRead = "sales.customers.read";
    public const string CustomersManage = "sales.customers.manage";

    public const string QuotationsRead = "sales.quotations.read";
    public const string QuotationsManage = "sales.quotations.manage";
    public const string QuotationsConvert = "sales.quotations.convert";

    public const string OrdersRead = "sales.orders.read";
    public const string OrdersManage = "sales.orders.manage";
    public const string OrdersDeliver = "sales.orders.deliver";

    public const string InvoicesRead = "sales.invoices.read";
    public const string InvoicesManage = "sales.invoices.manage";
    public const string InvoicesPost = "sales.invoices.post";

    public const string PaymentsRead = "sales.payments.read";
    public const string PaymentsManage = "sales.payments.manage";
    public const string PaymentsPost = "sales.payments.post";

    public static IReadOnlyCollection<PermissionDefinition> All { get; } =
    [
        new(CustomersRead, ModuleName, "Read Customers", "View customer directory and details."),
        new(CustomersManage, ModuleName, "Manage Customers", "Create, update, and deactivate customers."),
        new(QuotationsRead, ModuleName, "Read Quotations", "View sales quotations and line items."),
        new(QuotationsManage, ModuleName, "Manage Quotations", "Create, update, send, and cancel sales quotations."),
        new(QuotationsConvert, ModuleName, "Convert Quotations", "Convert sent quotations into sales orders."),
        new(OrdersRead, ModuleName, "Read Sales Orders", "View sales orders and delivery notes."),
        new(OrdersManage, ModuleName, "Manage Sales Orders", "Create, update, confirm, and cancel sales orders."),
        new(OrdersDeliver, ModuleName, "Deliver Sales Orders", "Record deliveries against confirmed sales orders."),
        new(InvoicesRead, ModuleName, "Read Sales Invoices", "View sales invoices and line items."),
        new(InvoicesManage, ModuleName, "Manage Sales Invoices", "Create, submit, and cancel sales invoices."),
        new(InvoicesPost, ModuleName, "Post Sales Invoices", "Post sales invoices to Accounts Receivable."),
        new(PaymentsRead, ModuleName, "Read Customer Payments", "View customer payments and invoice allocations."),
        new(PaymentsManage, ModuleName, "Manage Customer Payments", "Create, allocate, and cancel customer payments."),
        new(PaymentsPost, ModuleName, "Post Customer Payments", "Post and reverse customer payments in Accounts Receivable.")
    ];
}
