using OpenFlowErp.Core.Security;

namespace OpenFlowErp.Modules.Purchasing;

public static class PurchasingPermissions
{
    public const string ModuleName = "purchasing";

    public const string SuppliersRead = "purchasing.suppliers.read";
    public const string SuppliersManage = "purchasing.suppliers.manage";

    public const string OrdersRead = "purchasing.orders.read";
    public const string OrdersManage = "purchasing.orders.manage";
    public const string OrdersSubmit = "purchasing.orders.submit";
    public const string OrdersReceive = "purchasing.orders.receive";

    public const string BillsRead = "purchasing.bills.read";
    public const string BillsManage = "purchasing.bills.manage";
    public const string BillsPost = "purchasing.bills.post";

    public const string PaymentsRead = "purchasing.payments.read";
    public const string PaymentsManage = "purchasing.payments.manage";
    public const string PaymentsPost = "purchasing.payments.post";

    public static IReadOnlyCollection<PermissionDefinition> All { get; } =
    [
        new(SuppliersRead, ModuleName, "Read Suppliers", "View supplier master records and details."),
        new(SuppliersManage, ModuleName, "Manage Suppliers", "Create, update, activate, and deactivate suppliers."),
        new(OrdersRead, ModuleName, "Read Purchase Orders", "View purchase orders and goods receipts."),
        new(OrdersManage, ModuleName, "Manage Purchase Orders", "Create, edit, and cancel draft or submitted purchase orders."),
        new(OrdersSubmit, ModuleName, "Submit Purchase Orders", "Submit draft purchase orders to suppliers."),
        new(OrdersReceive, ModuleName, "Receive Purchase Orders", "Record goods receipts against submitted purchase orders."),
        new(BillsRead, ModuleName, "Read Purchase Bills", "View supplier bills and payable balances."),
        new(BillsManage, ModuleName, "Manage Purchase Bills", "Create, submit, and cancel draft or submitted purchase bills."),
        new(BillsPost, ModuleName, "Post Purchase Bills", "Post purchase bills to accounts payable and general ledger."),
        new(PaymentsRead, ModuleName, "Read Supplier Payments", "View supplier payments and bill allocations."),
        new(PaymentsManage, ModuleName, "Manage Supplier Payments", "Create, allocate, and cancel draft supplier payments."),
        new(PaymentsPost, ModuleName, "Post Supplier Payments", "Post and reverse supplier payments to accounts payable and general ledger.")
    ];
}
