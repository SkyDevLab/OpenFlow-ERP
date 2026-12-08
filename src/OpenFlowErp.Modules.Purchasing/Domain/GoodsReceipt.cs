using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Purchasing.Domain;

public sealed class GoodsReceipt : EntityBase
{
    private readonly List<GoodsReceiptLine> _lines = [];

    private GoodsReceipt()
    {
    }

    private GoodsReceipt(
        string receiptNumber,
        Guid purchaseOrderId,
        Guid warehouseId,
        Guid? storageLocationId,
        DateOnly receiptDate,
        string? referenceNumber,
        string? notes,
        DateTimeOffset receivedAtUtc,
        string? idempotencyKey)
    {
        IdempotencyKey = idempotencyKey;
        ReceiptNumber = receiptNumber;
        PurchaseOrderId = purchaseOrderId;
        WarehouseId = warehouseId;
        StorageLocationId = storageLocationId;
        ReceiptDate = receiptDate;
        ReferenceNumber = string.IsNullOrWhiteSpace(referenceNumber) ? null : referenceNumber.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        ReceivedAtUtc = receivedAtUtc;
    }

    public string ReceiptNumber { get; private set; } = string.Empty;

    public string? IdempotencyKey { get; private set; }

    public Guid PurchaseOrderId { get; private set; }

    public Guid WarehouseId { get; private set; }

    public Guid? StorageLocationId { get; private set; }

    public DateOnly ReceiptDate { get; private set; }

    public string? ReferenceNumber { get; private set; }

    public string? Notes { get; private set; }

    public DateTimeOffset ReceivedAtUtc { get; private set; }

    public IReadOnlyCollection<GoodsReceiptLine> Lines => _lines;

    public static GoodsReceipt Create(
        string receiptNumber,
        Guid purchaseOrderId,
        Guid warehouseId,
        Guid? storageLocationId,
        DateOnly receiptDate,
        string? referenceNumber,
        string? notes,
        DateTimeOffset receivedAtUtc,
        string? idempotencyKey = null)
    {
        if (string.IsNullOrWhiteSpace(receiptNumber))
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Receipt number is required.");
        }

        if (warehouseId == Guid.Empty)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Warehouse is required.");
        }

        return new GoodsReceipt(
            receiptNumber.Trim(),
            purchaseOrderId,
            warehouseId,
            storageLocationId,
            receiptDate,
            referenceNumber,
            notes,
            receivedAtUtc,
            string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim());
    }

    public GoodsReceiptLine AddLine(
        Guid purchaseOrderLineId,
        Guid productId,
        string productSku,
        string productName,
        string unitAbbreviation,
        decimal quantityReceived,
        decimal unitCost)
    {
        var line = new GoodsReceiptLine(
            Id,
            purchaseOrderLineId,
            productId,
            productSku,
            productName,
            unitAbbreviation,
            quantityReceived,
            unitCost);
        _lines.Add(line);
        return line;
    }
}
