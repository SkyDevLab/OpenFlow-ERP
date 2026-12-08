using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Purchasing.Domain;

public sealed class GoodsReceiptLine : EntityBase
{
    private GoodsReceiptLine()
    {
    }

    internal GoodsReceiptLine(
        Guid goodsReceiptId,
        Guid purchaseOrderLineId,
        Guid productId,
        string productSku,
        string productName,
        string unitAbbreviation,
        decimal quantityReceived,
        decimal unitCost)
    {
        if (quantityReceived <= 0)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Quantity received must be greater than zero.");
        }

        if (unitCost < 0)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Unit cost cannot be negative.");
        }

        GoodsReceiptId = goodsReceiptId;
        PurchaseOrderLineId = purchaseOrderLineId;
        ProductId = productId;
        ProductSku = productSku;
        ProductName = productName;
        UnitAbbreviation = unitAbbreviation;
        QuantityReceived = decimal.Round(quantityReceived, 4, MidpointRounding.AwayFromZero);
        UnitCost = decimal.Round(unitCost, 4, MidpointRounding.AwayFromZero);
    }

    public Guid GoodsReceiptId { get; private set; }

    public Guid PurchaseOrderLineId { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductSku { get; private set; } = string.Empty;

    public string ProductName { get; private set; } = string.Empty;

    public string UnitAbbreviation { get; private set; } = string.Empty;

    public decimal QuantityReceived { get; private set; }

    public decimal UnitCost { get; private set; }

    public Guid? InventoryMovementId { get; private set; }

    public decimal? BalanceOnHand { get; private set; }

    public decimal? TotalValueChange { get; private set; }

    internal void SetInventoryImpact(Guid movementId, decimal balanceOnHand, decimal? totalValueChange)
    {
        InventoryMovementId = movementId;
        BalanceOnHand = balanceOnHand;
        TotalValueChange = totalValueChange;
    }
}
