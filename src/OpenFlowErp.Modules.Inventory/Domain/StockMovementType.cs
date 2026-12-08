namespace OpenFlowErp.Modules.Inventory.Domain;

public enum StockMovementType
{
    OpeningBalance = 1,
    Receipt = 2,
    Issue = 3,
    AdjustmentIn = 4,
    AdjustmentOut = 5,
    TransferOut = 6,
    TransferIn = 7
}

public static class StockMovementTypeExtensions
{
    public static bool IsInbound(this StockMovementType movementType) => movementType switch
    {
        StockMovementType.OpeningBalance => true,
        StockMovementType.Receipt => true,
        StockMovementType.AdjustmentIn => true,
        StockMovementType.TransferIn => true,
        StockMovementType.Issue => false,
        StockMovementType.AdjustmentOut => false,
        StockMovementType.TransferOut => false,
        _ => throw new ArgumentOutOfRangeException(nameof(movementType), movementType, null)
    };

    public static decimal ToSignedQuantity(this StockMovementType movementType, decimal quantity)
    {
        if (quantity <= 0m)
        {
            throw new InventoryDomainException("Movement quantity must be greater than zero.");
        }

        return movementType.IsInbound() ? quantity : -quantity;
    }
}
