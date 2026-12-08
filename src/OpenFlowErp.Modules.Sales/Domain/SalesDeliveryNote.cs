using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Sales.Domain;

public sealed class SalesDeliveryNote : EntityBase
{
    private readonly List<SalesDeliveryNoteLine> _lines = [];

    private SalesDeliveryNote()
    {
    }

    public string DeliveryNumber { get; private set; } = string.Empty;

    public string? IdempotencyKey { get; private set; }

    public Guid SalesOrderId { get; private set; }

    public Guid WarehouseId { get; private set; }

    public Guid? StorageLocationId { get; private set; }

    public DateTimeOffset DeliveredAtUtc { get; private set; }

    public string? ReferenceNumber { get; private set; }

    public string? Notes { get; private set; }

    public IReadOnlyCollection<SalesDeliveryNoteLine> Lines => _lines;

    public static SalesDeliveryNote Create(
        string deliveryNumber,
        Guid salesOrderId,
        Guid warehouseId,
        Guid? storageLocationId,
        DateTimeOffset deliveredAtUtc,
        string? referenceNumber,
        string? notes,
        string? idempotencyKey = null)
    {
        if (string.IsNullOrWhiteSpace(deliveryNumber))
        {
            throw new SalesDomainException("Delivery number is required.");
        }

        if (warehouseId == Guid.Empty)
        {
            throw new SalesDomainException("Warehouse is required for delivery.");
        }

        return new SalesDeliveryNote
        {
            DeliveryNumber = deliveryNumber.Trim(),
            IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim(),
            SalesOrderId = salesOrderId,
            WarehouseId = warehouseId,
            StorageLocationId = storageLocationId,
            DeliveredAtUtc = deliveredAtUtc,
            ReferenceNumber = string.IsNullOrWhiteSpace(referenceNumber) ? null : referenceNumber.Trim(),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()
        };
    }

    public void AddLine(
        Guid salesOrderLineId,
        Guid productId,
        decimal quantityDelivered,
        Guid inventoryMovementId,
        decimal? unitCost,
        decimal? totalCogs)
    {
        _lines.Add(SalesDeliveryNoteLine.Create(
            Id,
            salesOrderLineId,
            productId,
            quantityDelivered,
            inventoryMovementId,
            unitCost,
            totalCogs));
    }
}

public sealed class SalesDeliveryNoteLine : EntityBase
{
    private SalesDeliveryNoteLine()
    {
    }

    public Guid DeliveryNoteId { get; private set; }

    public Guid SalesOrderLineId { get; private set; }

    public Guid ProductId { get; private set; }

    public decimal QuantityDelivered { get; private set; }

    public Guid InventoryMovementId { get; private set; }

    public decimal? UnitCost { get; private set; }

    public decimal? TotalCogs { get; private set; }

    internal static SalesDeliveryNoteLine Create(
        Guid deliveryNoteId,
        Guid salesOrderLineId,
        Guid productId,
        decimal quantityDelivered,
        Guid inventoryMovementId,
        decimal? unitCost,
        decimal? totalCogs)
    {
        return new SalesDeliveryNoteLine
        {
            DeliveryNoteId = deliveryNoteId,
            SalesOrderLineId = salesOrderLineId,
            ProductId = productId,
            QuantityDelivered = quantityDelivered,
            InventoryMovementId = inventoryMovementId,
            UnitCost = unitCost,
            TotalCogs = totalCogs
        };
    }
}
