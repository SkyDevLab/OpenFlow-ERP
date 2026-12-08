using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Sales.Domain;

public enum QuotationStatus
{
    Draft = 1,
    Sent = 2,
    Converted = 3,
    Cancelled = 4
}

public sealed class SalesQuotation : EntityBase
{
    private readonly List<SalesQuotationLine> _lines = [];

    private SalesQuotation()
    {
    }

    public string QuotationNumber { get; private set; } = string.Empty;

    public Guid CustomerId { get; private set; }

    public string CustomerNameSnapshot { get; private set; } = string.Empty;

    public DateOnly QuotationDate { get; private set; }

    public DateOnly? ValidUntil { get; private set; }

    public string CurrencyCode { get; private set; } = string.Empty;

    public QuotationStatus Status { get; private set; }

    public decimal Subtotal { get; private set; }

    public decimal TaxTotal { get; private set; }

    public decimal GrandTotal { get; private set; }

    public string? Notes { get; private set; }

    public Guid? ConvertedSalesOrderId { get; private set; }

    public DateTimeOffset? SentAtUtc { get; private set; }

    public DateTimeOffset? ConvertedAtUtc { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    public IReadOnlyCollection<SalesQuotationLine> Lines => _lines;

    public static SalesQuotation Create(
        string quotationNumber,
        Guid customerId,
        string customerNameSnapshot,
        DateOnly quotationDate,
        DateOnly? validUntil,
        string currencyCode,
        string? notes,
        IEnumerable<SalesQuotationLineInput> lines)
    {
        if (string.IsNullOrWhiteSpace(quotationNumber))
        {
            throw new SalesDomainException("Quotation number is required.");
        }

        var quotation = new SalesQuotation
        {
            QuotationNumber = quotationNumber.Trim(),
            Status = QuotationStatus.Draft
        };

        quotation.ApplyHeaderAndLines(customerId, customerNameSnapshot, quotationDate, validUntil, currencyCode, notes, lines);
        return quotation;
    }

    public void UpdateDraft(
        Guid customerId,
        string customerNameSnapshot,
        DateOnly quotationDate,
        DateOnly? validUntil,
        string currencyCode,
        string? notes,
        IEnumerable<SalesQuotationLineInput> lines)
    {
        if (Status != QuotationStatus.Draft)
        {
            throw new SalesDomainException(
                "Only draft quotations can be modified.",
                SalesErrorKind.Conflict);
        }

        ApplyHeaderAndLines(customerId, customerNameSnapshot, quotationDate, validUntil, currencyCode, notes, lines);
    }

    public void MarkSent(DateTimeOffset nowUtc)
    {
        if (Status != QuotationStatus.Draft)
        {
            throw new SalesDomainException(
                $"Cannot send quotation in '{Status}' status.",
                SalesErrorKind.Conflict);
        }

        if (_lines.Count == 0)
        {
            throw new SalesDomainException("Quotation must contain at least one line before sending.");
        }

        Status = QuotationStatus.Sent;
        SentAtUtc = nowUtc;
    }

    public void MarkConverted(Guid salesOrderId, DateTimeOffset nowUtc)
    {
        if (Status != QuotationStatus.Sent)
        {
            throw new SalesDomainException(
                $"Only sent quotations can be converted to a sales order (current status: '{Status}').",
                SalesErrorKind.Conflict);
        }

        Status = QuotationStatus.Converted;
        ConvertedSalesOrderId = salesOrderId;
        ConvertedAtUtc = nowUtc;
    }

    public void Cancel(DateTimeOffset nowUtc)
    {
        if (Status is QuotationStatus.Converted or QuotationStatus.Cancelled)
        {
            throw new SalesDomainException(
                $"Cannot cancel quotation in '{Status}' status.",
                SalesErrorKind.Conflict);
        }

        Status = QuotationStatus.Cancelled;
        CancelledAtUtc = nowUtc;
    }

    private void ApplyHeaderAndLines(
        Guid customerId,
        string customerNameSnapshot,
        DateOnly quotationDate,
        DateOnly? validUntil,
        string currencyCode,
        string? notes,
        IEnumerable<SalesQuotationLineInput> lines)
    {
        if (customerId == Guid.Empty)
        {
            throw new SalesDomainException("Customer is required.");
        }

        if (validUntil.HasValue && validUntil.Value < quotationDate)
        {
            throw new SalesDomainException("Valid until date cannot be earlier than quotation date.");
        }

        if (string.IsNullOrWhiteSpace(currencyCode))
        {
            throw new SalesDomainException("Currency code is required.");
        }

        var lineInputs = lines?.ToList() ?? [];
        if (lineInputs.Count == 0)
        {
            throw new SalesDomainException("Quotation must include at least one line.");
        }

        CustomerId = customerId;
        CustomerNameSnapshot = customerNameSnapshot.Trim();
        QuotationDate = quotationDate;
        ValidUntil = validUntil;
        CurrencyCode = currencyCode.Trim().ToUpperInvariant();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();

        _lines.Clear();
        decimal subtotal = 0m;
        decimal taxTotal = 0m;
        var lineNumber = 1;

        foreach (var input in lineInputs)
        {
            var line = SalesQuotationLine.Create(Id, lineNumber++, input);
            _lines.Add(line);
            subtotal += line.LineSubtotal;
            taxTotal += line.TaxAmount;
        }

        Subtotal = Math.Round(subtotal, 4, MidpointRounding.AwayFromZero);
        TaxTotal = Math.Round(taxTotal, 4, MidpointRounding.AwayFromZero);
        GrandTotal = Math.Round(Subtotal + TaxTotal, 4, MidpointRounding.AwayFromZero);
    }
}

public sealed record SalesQuotationLineInput(
    Guid ProductId,
    string ProductSkuSnapshot,
    string ProductNameSnapshot,
    string UnitAbbreviationSnapshot,
    decimal Quantity,
    decimal UnitPrice,
    decimal TaxRatePercent,
    string? Notes);

public sealed class SalesQuotationLine : EntityBase
{
    private SalesQuotationLine()
    {
    }

    public Guid QuotationId { get; private set; }

    public int LineNumber { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductSkuSnapshot { get; private set; } = string.Empty;

    public string ProductNameSnapshot { get; private set; } = string.Empty;

    public string UnitAbbreviationSnapshot { get; private set; } = string.Empty;

    public decimal Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal TaxRatePercent { get; private set; }

    public decimal LineSubtotal { get; private set; }

    public decimal TaxAmount { get; private set; }

    public decimal LineTotal { get; private set; }

    public string? Notes { get; private set; }

    internal static SalesQuotationLine Create(Guid quotationId, int lineNumber, SalesQuotationLineInput input)
    {
        if (input.ProductId == Guid.Empty)
        {
            throw new SalesDomainException("Product is required on every quotation line.");
        }

        if (input.Quantity <= 0)
        {
            throw new SalesDomainException("Line quantity must be greater than zero.");
        }

        if (input.UnitPrice < 0)
        {
            throw new SalesDomainException("Line unit price cannot be negative.");
        }

        if (input.TaxRatePercent < 0)
        {
            throw new SalesDomainException("Line tax rate cannot be negative.");
        }

        var lineSubtotal = Math.Round(input.Quantity * input.UnitPrice, 4, MidpointRounding.AwayFromZero);
        var taxAmount = Math.Round(lineSubtotal * (input.TaxRatePercent / 100m), 4, MidpointRounding.AwayFromZero);
        var lineTotal = Math.Round(lineSubtotal + taxAmount, 4, MidpointRounding.AwayFromZero);

        return new SalesQuotationLine
        {
            QuotationId = quotationId,
            LineNumber = lineNumber,
            ProductId = input.ProductId,
            ProductSkuSnapshot = input.ProductSkuSnapshot.Trim(),
            ProductNameSnapshot = input.ProductNameSnapshot.Trim(),
            UnitAbbreviationSnapshot = input.UnitAbbreviationSnapshot.Trim(),
            Quantity = input.Quantity,
            UnitPrice = input.UnitPrice,
            TaxRatePercent = input.TaxRatePercent,
            LineSubtotal = lineSubtotal,
            TaxAmount = taxAmount,
            LineTotal = lineTotal,
            Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim()
        };
    }
}
