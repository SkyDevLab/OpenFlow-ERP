using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Inventory.Domain;

/// <summary>
/// Append-only, immutable stock movement ledger entry.
/// Historical movements must never be modified or deleted; corrections use adjustments or reversals.
/// </summary>
public sealed class StockMovement : EntityBase
{
    private StockMovement()
    {
    }

    public StockMovement(
        Guid productId,
        Guid warehouseId,
        Guid? storageLocationId,
        StockMovementType movementType,
        decimal quantity,
        string? referenceNumber,
        string? reason,
        DateTimeOffset occurredAtUtc,
        Guid? transferGroupId = null,
        Guid? reversedMovementId = null)
    {
        if (productId == Guid.Empty)
        {
            throw new InventoryDomainException("ProductId is required for a stock movement.");
        }

        if (warehouseId == Guid.Empty)
        {
            throw new InventoryDomainException("WarehouseId is required for a stock movement.");
        }

        if (quantity <= 0m)
        {
            throw new InventoryDomainException("Movement quantity must be greater than zero.");
        }

        ProductId = productId;
        WarehouseId = warehouseId;
        StorageLocationId = storageLocationId;
        MovementType = movementType;
        Quantity = quantity;
        ReferenceNumber = string.IsNullOrWhiteSpace(referenceNumber) ? null : referenceNumber.Trim();
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        OccurredAtUtc = occurredAtUtc;
        TransferGroupId = transferGroupId;
        ReversedMovementId = reversedMovementId;
    }

    public Guid ProductId { get; private set; }

    public Guid WarehouseId { get; private set; }

    public Guid? StorageLocationId { get; private set; }

    public StockMovementType MovementType { get; private set; }

    public decimal Quantity { get; private set; }

    public string? ReferenceNumber { get; private set; }

    public string? Reason { get; private set; }

    public Guid? TransferGroupId { get; private set; }

    public Guid? ReversedMovementId { get; private set; }

    public DateTimeOffset OccurredAtUtc { get; private set; }
}
