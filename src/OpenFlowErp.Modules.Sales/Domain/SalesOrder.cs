using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Sales.Domain;

public enum SalesOrderStatus
{
    Draft = 1,
    Confirmed = 2,
    PartiallyDelivered = 3,
    Delivered = 4,
    Cancelled = 5
}

public sealed class SalesOrder : EntityBase
{
    private readonly List<SalesOrderLine> _lines = [];
    private readonly List<SalesDeliveryNote> _deliveries = [];

    private SalesOrder()
    {
    }

    public string OrderNumber { get; private set; } = string.Empty;

    public Guid CustomerId { get; private set; }

    public string CustomerNameSnapshot { get; private set; } = string.Empty;

    public Guid? SourceQuotationId { get; private set; }

    public DateOnly OrderDate { get; private set; }

    public DateOnly? ExpectedDeliveryDate { get; private set; }

    public string CurrencyCode { get; private set; } = string.Empty;

    public SalesOrderStatus Status { get; private set; }

    public decimal Subtotal { get; private set; }

    public decimal TaxTotal { get; private set; }

    public decimal GrandTotal { get; private set; }

    public string? Notes { get; private set; }

    public DateTimeOffset? ConfirmedAtUtc { get; private set; }

    public DateTimeOffset? DeliveredAtUtc { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    public IReadOnlyCollection<SalesOrderLine> Lines => _lines;

    public IReadOnlyCollection<SalesDeliveryNote> Deliveries => _deliveries;

    public static SalesOrder Create(
        string orderNumber,
        Guid customerId,
        string customerNameSnapshot,
        Guid? sourceQuotationId,
        DateOnly orderDate,
        DateOnly? expectedDeliveryDate,
        string currencyCode,
        string? notes,
        IEnumerable<SalesOrderLineInput> lines)
    {
        if (string.IsNullOrWhiteSpace(orderNumber))
        {
            throw new SalesDomainException("Sales order number is required.");
        }

        var order = new SalesOrder
        {
            OrderNumber = orderNumber.Trim(),
            SourceQuotationId = sourceQuotationId,
            Status = SalesOrderStatus.Draft
        };

        order.ApplyHeaderAndLines(customerId, customerNameSnapshot, orderDate, expectedDeliveryDate, currencyCode, notes, lines);
        return order;
    }

    public void UpdateDraft(
        Guid customerId,
        string customerNameSnapshot,
        DateOnly orderDate,
        DateOnly? expectedDeliveryDate,
        string currencyCode,
        string? notes,
        IEnumerable<SalesOrderLineInput> lines)
    {
        if (Status != SalesOrderStatus.Draft)
        {
            throw new SalesDomainException(
                "Only draft sales orders can be modified.",
                SalesErrorKind.Conflict);
        }

        ApplyHeaderAndLines(customerId, customerNameSnapshot, orderDate, expectedDeliveryDate, currencyCode, notes, lines);
    }

    public void Confirm(DateTimeOffset nowUtc)
    {
        if (Status != SalesOrderStatus.Draft)
        {
            throw new SalesDomainException(
                $"Cannot confirm sales order in '{Status}' status.",
                SalesErrorKind.Conflict);
        }

        if (_lines.Count == 0)
        {
            throw new SalesDomainException("Sales order must contain at least one line before confirming.");
        }

        Status = SalesOrderStatus.Confirmed;
        ConfirmedAtUtc = nowUtc;
    }

    public void Cancel(DateTimeOffset nowUtc)
    {
        if (Status is SalesOrderStatus.Delivered or SalesOrderStatus.PartiallyDelivered or SalesOrderStatus.Cancelled)
        {
            throw new SalesDomainException(
                $"Cannot cancel sales order in '{Status}' status.",
                SalesErrorKind.Conflict);
        }

        Status = SalesOrderStatus.Cancelled;
        CancelledAtUtc = nowUtc;
    }

    public void EnsureCanDeliver()
    {
        if (Status is not (SalesOrderStatus.Confirmed or SalesOrderStatus.PartiallyDelivered))
        {
            throw new SalesDomainException(
                $"Deliveries can only be recorded for Confirmed or PartiallyDelivered sales orders (current status: '{Status}').",
                SalesErrorKind.Conflict);
        }
    }

    public void RecordDelivery(SalesDeliveryNote deliveryNote, DateTimeOffset nowUtc)
    {
        EnsureCanDeliver();
        _deliveries.Add(deliveryNote);

        var allDelivered = _lines.All(l => l.QuantityDelivered >= l.QuantityOrdered);
        if (allDelivered)
        {
            Status = SalesOrderStatus.Delivered;
            DeliveredAtUtc = nowUtc;
        }
        else
        {
            Status = SalesOrderStatus.PartiallyDelivered;
        }
    }

    private void ApplyHeaderAndLines(
        Guid customerId,
        string customerNameSnapshot,
        DateOnly orderDate,
        DateOnly? expectedDeliveryDate,
        string currencyCode,
        string? notes,
        IEnumerable<SalesOrderLineInput> lines)
    {
        if (customerId == Guid.Empty)
        {
            throw new SalesDomainException("Customer is required.");
        }

        if (expectedDeliveryDate.HasValue && expectedDeliveryDate.Value < orderDate)
        {
            throw new SalesDomainException("Expected delivery date cannot be earlier than order date.");
        }

        if (string.IsNullOrWhiteSpace(currencyCode))
        {
            throw new SalesDomainException("Currency code is required.");
        }

        var lineInputs = lines?.ToList() ?? [];
        if (lineInputs.Count == 0)
        {
            throw new SalesDomainException("Sales order must include at least one line.");
        }

        CustomerId = customerId;
        CustomerNameSnapshot = customerNameSnapshot.Trim();
        OrderDate = orderDate;
        ExpectedDeliveryDate = expectedDeliveryDate;
        CurrencyCode = currencyCode.Trim().ToUpperInvariant();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();

        _lines.Clear();
        decimal subtotal = 0m;
        decimal taxTotal = 0m;
        var lineNumber = 1;

        foreach (var input in lineInputs)
        {
            var line = SalesOrderLine.Create(Id, lineNumber++, input);
            _lines.Add(line);
            subtotal += line.LineSubtotal;
            taxTotal += line.TaxAmount;
        }

        Subtotal = Math.Round(subtotal, 4, MidpointRounding.AwayFromZero);
        TaxTotal = Math.Round(taxTotal, 4, MidpointRounding.AwayFromZero);
        GrandTotal = Math.Round(Subtotal + TaxTotal, 4, MidpointRounding.AwayFromZero);
    }
}

public sealed record SalesOrderLineInput(
    Guid ProductId,
    string ProductSkuSnapshot,
    string ProductNameSnapshot,
    string UnitAbbreviationSnapshot,
    decimal QuantityOrdered,
    decimal UnitPrice,
    decimal TaxRatePercent,
    string? Notes);

public sealed class SalesOrderLine : EntityBase
{
    private SalesOrderLine()
    {
    }

    public Guid SalesOrderId { get; private set; }

    public int LineNumber { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductSkuSnapshot { get; private set; } = string.Empty;

    public string ProductNameSnapshot { get; private set; } = string.Empty;

    public string UnitAbbreviationSnapshot { get; private set; } = string.Empty;

    public decimal QuantityOrdered { get; private set; }

    public decimal QuantityDelivered { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal TaxRatePercent { get; private set; }

    public decimal LineSubtotal { get; private set; }

    public decimal TaxAmount { get; private set; }

    public decimal LineTotal { get; private set; }

    public string? Notes { get; private set; }

    public decimal RemainingQuantity => Math.Max(0m, QuantityOrdered - QuantityDelivered);

    internal static SalesOrderLine Create(Guid salesOrderId, int lineNumber, SalesOrderLineInput input)
    {
        if (input.ProductId == Guid.Empty)
        {
            throw new SalesDomainException("Product is required on every sales order line.");
        }

        if (input.QuantityOrdered <= 0)
        {
            throw new SalesDomainException("Ordered quantity must be greater than zero.");
        }

        if (input.UnitPrice < 0)
        {
            throw new SalesDomainException("Unit price cannot be negative.");
        }

        if (input.TaxRatePercent < 0)
        {
            throw new SalesDomainException("Tax rate cannot be negative.");
        }

        var lineSubtotal = Math.Round(input.QuantityOrdered * input.UnitPrice, 4, MidpointRounding.AwayFromZero);
        var taxAmount = Math.Round(lineSubtotal * (input.TaxRatePercent / 100m), 4, MidpointRounding.AwayFromZero);
        var lineTotal = Math.Round(lineSubtotal + taxAmount, 4, MidpointRounding.AwayFromZero);

        return new SalesOrderLine
        {
            SalesOrderId = salesOrderId,
            LineNumber = lineNumber,
            ProductId = input.ProductId,
            ProductSkuSnapshot = input.ProductSkuSnapshot.Trim(),
            ProductNameSnapshot = input.ProductNameSnapshot.Trim(),
            UnitAbbreviationSnapshot = input.UnitAbbreviationSnapshot.Trim(),
            QuantityOrdered = input.QuantityOrdered,
            QuantityDelivered = 0m,
            UnitPrice = input.UnitPrice,
            TaxRatePercent = input.TaxRatePercent,
            LineSubtotal = lineSubtotal,
            TaxAmount = taxAmount,
            LineTotal = lineTotal,
            Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim()
        };
    }

    internal void ApplyDeliveredQuantity(decimal quantity)
    {
        if (quantity <= 0)
        {
            throw new SalesDomainException("Delivered quantity must be greater than zero.");
        }

        if (QuantityDelivered + quantity > QuantityOrdered)
        {
            throw new SalesDomainException(
                $"Cannot deliver {quantity} for product '{ProductSkuSnapshot}'; only {RemainingQuantity} remaining.",
                SalesErrorKind.Conflict);
        }

        QuantityDelivered += quantity;
    }
}
