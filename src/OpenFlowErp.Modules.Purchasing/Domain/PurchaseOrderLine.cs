using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Purchasing.Domain;

public sealed class PurchaseOrderLine : EntityBase
{
    private PurchaseOrderLine()
    {
    }

    internal PurchaseOrderLine(
        Guid purchaseOrderId,
        int lineNumber,
        Guid productId,
        string productSku,
        string productName,
        string unitAbbreviation,
        decimal orderedQuantity,
        decimal unitPrice,
        decimal taxRatePercent,
        string? notes)
    {
        if (lineNumber <= 0)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Line number must be positive.");
        }

        if (orderedQuantity <= 0)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Ordered quantity must be greater than zero.");
        }

        if (unitPrice < 0)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Unit price cannot be negative.");
        }

        if (taxRatePercent < 0 || taxRatePercent > 100)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Tax rate must be between 0 and 100.");
        }

        PurchaseOrderId = purchaseOrderId;
        LineNumber = lineNumber;
        ProductId = productId;
        ProductSku = productSku;
        ProductName = productName;
        UnitAbbreviation = unitAbbreviation;
        OrderedQuantity = decimal.Round(orderedQuantity, 4, MidpointRounding.AwayFromZero);
        ReceivedQuantity = 0m;
        BilledQuantity = 0m;
        UnitPrice = decimal.Round(unitPrice, 4, MidpointRounding.AwayFromZero);
        TaxRatePercent = decimal.Round(taxRatePercent, 4, MidpointRounding.AwayFromZero);
        LineSubtotal = decimal.Round(OrderedQuantity * UnitPrice, 4, MidpointRounding.AwayFromZero);
        TaxAmount = decimal.Round(LineSubtotal * (TaxRatePercent / 100m), 4, MidpointRounding.AwayFromZero);
        LineTotal = decimal.Round(LineSubtotal + TaxAmount, 4, MidpointRounding.AwayFromZero);
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
    }

    public Guid PurchaseOrderId { get; private set; }

    public int LineNumber { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductSku { get; private set; } = string.Empty;

    public string ProductName { get; private set; } = string.Empty;

    public string UnitAbbreviation { get; private set; } = string.Empty;

    public decimal OrderedQuantity { get; private set; }

    public decimal ReceivedQuantity { get; private set; }

    public decimal BilledQuantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal TaxRatePercent { get; private set; }

    public decimal LineSubtotal { get; private set; }

    public decimal TaxAmount { get; private set; }

    public decimal LineTotal { get; private set; }

    public string? Notes { get; private set; }

    public decimal RemainingQuantity => OrderedQuantity - ReceivedQuantity;

    public decimal BillableQuantity => ReceivedQuantity - BilledQuantity;

    internal void RecordReceived(decimal quantity)
    {
        if (quantity <= 0)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Received quantity must be greater than zero.");
        }

        if (ReceivedQuantity + quantity > OrderedQuantity)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Cannot receive {quantity} for {ProductSku}; only {RemainingQuantity} remaining.");
        }

        ReceivedQuantity = decimal.Round(ReceivedQuantity + quantity, 4, MidpointRounding.AwayFromZero);
    }

    internal void RecordBilled(decimal quantity)
    {
        if (quantity <= 0)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Billed quantity must be greater than zero.");
        }

        if (ReceivedQuantity <= 0)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Purchase order line {ProductSku} has not been received yet.");
        }

        if (BilledQuantity + quantity > ReceivedQuantity)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Cannot bill {quantity} for {ProductSku}; only {BillableQuantity} billable from received quantity {ReceivedQuantity}.");
        }

        BilledQuantity = decimal.Round(BilledQuantity + quantity, 4, MidpointRounding.AwayFromZero);
    }

    internal void ReleaseBilled(decimal quantity)
    {
        if (quantity <= 0)
        {
            return;
        }

        BilledQuantity = decimal.Round(Math.Max(0m, BilledQuantity - quantity), 4, MidpointRounding.AwayFromZero);
    }
}
