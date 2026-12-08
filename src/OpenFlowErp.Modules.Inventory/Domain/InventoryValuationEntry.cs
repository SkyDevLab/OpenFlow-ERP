namespace OpenFlowErp.Modules.Inventory.Domain;

using OpenFlowErp.Core.Domain;

/// <summary>
/// Append-only, immutable inventory valuation ledger entry.
/// Historical entries must never be modified or deleted; corrections use explicit reversal entries.
/// </summary>
public sealed class InventoryValuationEntry : EntityBase
{
    private InventoryValuationEntry()
    {
    }

    internal InventoryValuationEntry(
        Guid valuationAccountId,
        Guid productId,
        Guid warehouseId,
        Guid? storageLocationId,
        Guid sourceStockMovementId,
        StockMovementType sourceOperationType,
        decimal quantityChange,
        decimal unitCost,
        decimal totalValueChange,
        string currencyCode,
        decimal resultingQuantity,
        decimal resultingInventoryValue,
        decimal resultingMovingAverageUnitCost,
        DateOnly effectiveDate,
        Guid? reversedValuationEntryId = null)
    {
        if (valuationAccountId == Guid.Empty)
        {
            throw new InventoryDomainException("ValuationAccountId is required.");
        }

        if (productId == Guid.Empty)
        {
            throw new InventoryDomainException("ProductId is required.");
        }

        if (warehouseId == Guid.Empty)
        {
            throw new InventoryDomainException("WarehouseId is required.");
        }

        if (sourceStockMovementId == Guid.Empty)
        {
            throw new InventoryDomainException("SourceStockMovementId is required.");
        }

        if (resultingQuantity < 0m)
        {
            throw new InventoryDomainException("Resulting quantity cannot be negative.");
        }

        if (resultingInventoryValue < 0m)
        {
            throw new InventoryDomainException("Resulting inventory value cannot be negative.");
        }

        if (resultingMovingAverageUnitCost < 0m)
        {
            throw new InventoryDomainException("Resulting moving average unit cost cannot be negative.");
        }

        if (reversedValuationEntryId.HasValue && reversedValuationEntryId.Value == Guid.Empty)
        {
            throw new InventoryDomainException("ReversedValuationEntryId cannot be an empty GUID.");
        }

        ValuationAccountId = valuationAccountId;
        ProductId = productId;
        WarehouseId = warehouseId;
        StorageLocationId = storageLocationId;
        SourceStockMovementId = sourceStockMovementId;
        SourceOperationType = sourceOperationType;
        QuantityChange = quantityChange;
        UnitCost = unitCost;
        TotalValueChange = totalValueChange;
        CurrencyCode = currencyCode;
        ResultingQuantity = resultingQuantity;
        ResultingInventoryValue = resultingInventoryValue;
        ResultingMovingAverageUnitCost = resultingMovingAverageUnitCost;
        EffectiveDate = effectiveDate;
        ReversedValuationEntryId = reversedValuationEntryId;
    }

    public Guid ValuationAccountId { get; private set; }

    public Guid ProductId { get; private set; }

    public Guid WarehouseId { get; private set; }

    public Guid? StorageLocationId { get; private set; }

    public Guid SourceStockMovementId { get; private set; }

    public StockMovementType SourceOperationType { get; private set; }

    public decimal QuantityChange { get; private set; }

    public decimal UnitCost { get; private set; }

    public decimal TotalValueChange { get; private set; }

    public string CurrencyCode { get; private set; } = string.Empty;

    public decimal ResultingQuantity { get; private set; }

    public decimal ResultingInventoryValue { get; private set; }

    public decimal ResultingMovingAverageUnitCost { get; private set; }

    public DateOnly EffectiveDate { get; private set; }

    public Guid? ReversedValuationEntryId { get; private set; }
}
