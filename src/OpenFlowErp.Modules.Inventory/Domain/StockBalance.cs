using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Inventory.Domain;

/// <summary>
/// Transactionally maintained stock balance for a (Product, Warehouse, StorageLocation) key.
/// </summary>
public sealed class StockBalance : EntityBase
{
    private StockBalance()
    {
    }

    public StockBalance(Guid productId, Guid warehouseId, Guid? storageLocationId)
    {
        if (productId == Guid.Empty)
        {
            throw new InventoryDomainException("ProductId is required for stock balance.");
        }

        if (warehouseId == Guid.Empty)
        {
            throw new InventoryDomainException("WarehouseId is required for stock balance.");
        }

        ProductId = productId;
        WarehouseId = warehouseId;
        StorageLocationId = storageLocationId;
        QuantityOnHand = 0m;
        Version = 1L;
    }

    public Guid ProductId { get; private set; }

    public Guid WarehouseId { get; private set; }

    public Guid? StorageLocationId { get; private set; }

    public decimal QuantityOnHand { get; private set; }

    /// <summary>
    /// Portable optimistic concurrency token incremented on every balance update.
    /// </summary>
    public long Version { get; private set; }

    public void ApplyDelta(decimal delta)
    {
        var next = QuantityOnHand + delta;
        if (next < 0m)
        {
            throw new InventoryDomainException(
                $"Insufficient stock. Available: {QuantityOnHand}, requested change: {delta}.",
                InventoryErrorKind.InsufficientStock);
        }

        QuantityOnHand = next;
        Version++;
    }
}
