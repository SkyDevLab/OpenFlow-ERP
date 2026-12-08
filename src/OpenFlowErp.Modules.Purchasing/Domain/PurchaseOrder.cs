using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Purchasing.Domain;

public sealed class PurchaseOrder : EntityBase
{
    private readonly List<PurchaseOrderLine> _lines = [];
    private readonly List<GoodsReceipt> _receipts = [];

    private PurchaseOrder()
    {
    }

    private PurchaseOrder(
        string orderNumber,
        Guid supplierId,
        string supplierName,
        DateOnly orderDate,
        DateOnly? expectedDate,
        string currencyCode,
        string? referenceNumber,
        string? notes)
    {
        OrderNumber = orderNumber;
        SupplierId = supplierId;
        SupplierName = supplierName;
        Status = PurchaseOrderStatus.Draft;
        OrderDate = orderDate;
        ExpectedDate = expectedDate;
        CurrencyCode = currencyCode;
        ReferenceNumber = string.IsNullOrWhiteSpace(referenceNumber) ? null : referenceNumber.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        Version = 1;
    }

    public string OrderNumber { get; private set; } = string.Empty;

    public Guid SupplierId { get; private set; }

    public string SupplierName { get; private set; } = string.Empty;

    public PurchaseOrderStatus Status { get; private set; }

    public DateOnly OrderDate { get; private set; }

    public DateOnly? ExpectedDate { get; private set; }

    public string CurrencyCode { get; private set; } = "USD";

    public string? ReferenceNumber { get; private set; }

    public string? Notes { get; private set; }

    public decimal Subtotal { get; private set; }

    public decimal TaxTotal { get; private set; }

    public decimal GrandTotal { get; private set; }

    public DateTimeOffset? SubmittedAtUtc { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    public long Version { get; private set; }

    public IReadOnlyCollection<PurchaseOrderLine> Lines => _lines;

    public IReadOnlyCollection<GoodsReceipt> Receipts => _receipts;

    public static PurchaseOrder Create(
        string orderNumber,
        Guid supplierId,
        string supplierName,
        DateOnly orderDate,
        DateOnly? expectedDate,
        string currencyCode,
        string? referenceNumber,
        string? notes,
        IEnumerable<(Guid ProductId, string ProductSku, string ProductName, string UnitAbbreviation, decimal OrderedQuantity, decimal UnitPrice, decimal TaxRatePercent, string? Notes)> lines)
    {
        if (string.IsNullOrWhiteSpace(orderNumber))
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Order number is required.");
        }

        if (expectedDate.HasValue && expectedDate.Value < orderDate)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Expected date cannot be earlier than order date.");
        }

        var normalizedCurrency = string.IsNullOrWhiteSpace(currencyCode)
            ? "USD"
            : currencyCode.Trim().ToUpperInvariant();

        if (normalizedCurrency.Length != 3)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Currency code must be 3 letters.");
        }

        var order = new PurchaseOrder(
            orderNumber.Trim(),
            supplierId,
            supplierName.Trim(),
            orderDate,
            expectedDate,
            normalizedCurrency,
            referenceNumber,
            notes);

        order.ReplaceLinesInternal(lines);
        return order;
    }

    public void UpdateDraft(
        Guid supplierId,
        string supplierName,
        DateOnly orderDate,
        DateOnly? expectedDate,
        string currencyCode,
        string? referenceNumber,
        string? notes,
        IEnumerable<(Guid ProductId, string ProductSku, string ProductName, string UnitAbbreviation, decimal OrderedQuantity, decimal UnitPrice, decimal TaxRatePercent, string? Notes)> lines)
    {
        if (Status != PurchaseOrderStatus.Draft)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                "Only draft purchase orders can be edited.");
        }

        if (expectedDate.HasValue && expectedDate.Value < orderDate)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Expected date cannot be earlier than order date.");
        }

        var normalizedCurrency = string.IsNullOrWhiteSpace(currencyCode)
            ? "USD"
            : currencyCode.Trim().ToUpperInvariant();

        if (normalizedCurrency.Length != 3)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Currency code must be 3 letters.");
        }

        SupplierId = supplierId;
        SupplierName = supplierName.Trim();
        OrderDate = orderDate;
        ExpectedDate = expectedDate;
        CurrencyCode = normalizedCurrency;
        ReferenceNumber = string.IsNullOrWhiteSpace(referenceNumber) ? null : referenceNumber.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();

        ReplaceLinesInternal(lines);
        Version++;
    }

    public void Submit(DateTimeOffset submittedAtUtc)
    {
        if (Status != PurchaseOrderStatus.Draft)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Purchase order {OrderNumber} cannot be submitted from status {Status}.");
        }

        if (_lines.Count == 0)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Purchase order must have at least one line before submitting.");
        }

        Status = PurchaseOrderStatus.Submitted;
        SubmittedAtUtc = submittedAtUtc;
        Version++;
    }

    public void Cancel(DateTimeOffset cancelledAtUtc)
    {
        if (Status is not (PurchaseOrderStatus.Draft or PurchaseOrderStatus.Submitted))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Purchase order {OrderNumber} cannot be cancelled from status {Status}.");
        }

        Status = PurchaseOrderStatus.Cancelled;
        CancelledAtUtc = cancelledAtUtc;
        Version++;
    }

    public void EnsureCanReceive()
    {
        if (Status is not (PurchaseOrderStatus.Submitted or PurchaseOrderStatus.PartiallyReceived))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Purchase order {OrderNumber} cannot receive goods in status {Status}.");
        }
    }

    public void ApplyReceipt(GoodsReceipt receipt, IReadOnlyDictionary<Guid, decimal> receivedQuantitiesByLineId)
    {
        EnsureCanReceive();

        if (receivedQuantitiesByLineId.Count == 0)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "At least one receipt line with positive quantity is required.");
        }

        foreach (var (lineId, qty) in receivedQuantitiesByLineId)
        {
            var line = _lines.FirstOrDefault(l => l.Id == lineId)
                ?? throw new PurchasingDomainException(
                    PurchasingErrorKind.NotFound,
                    $"Purchase order line {lineId} was not found on order {OrderNumber}.");

            line.RecordReceived(qty);
        }

        _receipts.Add(receipt);

        var allReceived = _lines.All(l => l.ReceivedQuantity >= l.OrderedQuantity);
        Status = allReceived ? PurchaseOrderStatus.Received : PurchaseOrderStatus.PartiallyReceived;
        Version++;
    }

    private void ReplaceLinesInternal(
        IEnumerable<(Guid ProductId, string ProductSku, string ProductName, string UnitAbbreviation, decimal OrderedQuantity, decimal UnitPrice, decimal TaxRatePercent, string? Notes)> lines)
    {
        var list = lines.ToList();
        if (list.Count == 0)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Purchase order must contain at least one line.");
        }

        _lines.Clear();
        var lineNumber = 1;
        foreach (var item in list)
        {
            _lines.Add(new PurchaseOrderLine(
                Id,
                lineNumber++,
                item.ProductId,
                item.ProductSku,
                item.ProductName,
                item.UnitAbbreviation,
                item.OrderedQuantity,
                item.UnitPrice,
                item.TaxRatePercent,
                item.Notes));
        }

        Subtotal = decimal.Round(_lines.Sum(l => l.LineSubtotal), 4, MidpointRounding.AwayFromZero);
        TaxTotal = decimal.Round(_lines.Sum(l => l.TaxAmount), 4, MidpointRounding.AwayFromZero);
        GrandTotal = decimal.Round(Subtotal + TaxTotal, 4, MidpointRounding.AwayFromZero);
    }
}
