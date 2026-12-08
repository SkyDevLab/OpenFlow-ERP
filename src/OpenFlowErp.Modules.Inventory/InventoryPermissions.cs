using OpenFlowErp.Core.Security;

namespace OpenFlowErp.Modules.Inventory;

public static class InventoryPermissions
{
    public const string ModuleName = "inventory";

    public const string WarehousesRead = "inventory.warehouses.read";
    public const string WarehousesManage = "inventory.warehouses.manage";

    public const string StockRead = "inventory.stock.read";
    public const string StockOpen = "inventory.stock.open";
    public const string StockReceive = "inventory.stock.receive";
    public const string StockIssue = "inventory.stock.issue";
    public const string StockAdjust = "inventory.stock.adjust";
    public const string StockTransfer = "inventory.stock.transfer";
    public const string StockReverse = "inventory.stock.reverse";

    public static IReadOnlyCollection<PermissionDefinition> All { get; } =
    [
        new(WarehousesRead, ModuleName, "Read Warehouses", "View warehouses and storage locations."),
        new(WarehousesManage, ModuleName, "Manage Warehouses", "Create, update, and deactivate warehouses and storage locations."),
        new(StockRead, ModuleName, "Read Stock & Movements", "View stock balances, movement ledger, and reconciliation."),
        new(StockOpen, ModuleName, "Record Opening Stock", "Record initial opening stock balances."),
        new(StockReceive, ModuleName, "Receive Stock", "Record incoming stock receipts."),
        new(StockIssue, ModuleName, "Issue Stock", "Record outgoing stock issues."),
        new(StockAdjust, ModuleName, "Adjust Stock", "Record positive or negative stock adjustments."),
        new(StockTransfer, ModuleName, "Transfer Stock", "Transfer stock between warehouses and storage locations."),
        new(StockReverse, ModuleName, "Reverse Stock Transfers", "Create compensating reversals for stock transfers.")
    ];
}
