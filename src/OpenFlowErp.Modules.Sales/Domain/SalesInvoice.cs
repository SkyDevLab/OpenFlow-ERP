using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Sales.Domain;

public enum SalesInvoiceStatus
{
    Draft = 1,
    Submitted = 2,
    Posted = 3,
    PartiallyPaid = 4,
    Paid = 5,
    Overdue = 6,
    Cancelled = 7
}

public sealed record SalesInvoiceLineInput(
    Guid? SalesOrderLineId,
    Guid ProductId,
    string ProductSku,
    string ProductName,
    string UnitAbbreviation,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    decimal TaxRatePercent,
    string RevenueAccountCode);

public sealed class SalesInvoice : EntityBase
{
    private readonly List<SalesInvoiceLine> _lines = [];

    private SalesInvoice()
    {
    }

    public string InvoiceNumber { get; private set; } = string.Empty;

    public Guid CustomerId { get; private set; }

    public string CustomerNameSnapshot { get; private set; } = string.Empty;

    public Guid? SalesOrderId { get; private set; }

    public DateOnly InvoiceDate { get; private set; }

    public DateOnly DueDate { get; private set; }

    public string CurrencyCode { get; private set; } = string.Empty;

    public string? ReferenceNumber { get; private set; }

    public string? Notes { get; private set; }

    public string? ReceivableAccountCode { get; private set; }

    public string? TaxAccountCode { get; private set; }

    public SalesInvoiceStatus Status { get; private set; }

    public decimal Subtotal { get; private set; }

    public decimal DiscountTotal { get; private set; }

    public decimal TaxTotal { get; private set; }

    public decimal GrandTotal { get; private set; }

    public decimal PaidAmount { get; private set; }

    public decimal OutstandingAmount { get; private set; }

    public Guid? PostedJournalId { get; private set; }

    public string? PostedJournalNumber { get; private set; }

    public DateTimeOffset? PostedAtUtc { get; private set; }

    public DateTimeOffset? SubmittedAtUtc { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    public int Version { get; private set; } = 1;

    public IReadOnlyCollection<SalesInvoiceLine> Lines => _lines;

    public static SalesInvoice Create(
        string invoiceNumber,
        Guid customerId,
        string customerNameSnapshot,
        Guid? salesOrderId,
        DateOnly invoiceDate,
        DateOnly dueDate,
        string currencyCode,
        string? referenceNumber,
        string? notes,
        string? receivableAccountCode,
        string? taxAccountCode,
        IEnumerable<SalesInvoiceLineInput> lines)
    {
        if (string.IsNullOrWhiteSpace(invoiceNumber))
        {
            throw new SalesDomainException("Invoice number is required.");
        }

        if (customerId == Guid.Empty)
        {
            throw new SalesDomainException("Customer is required.");
        }

        if (dueDate < invoiceDate)
        {
            throw new SalesDomainException("Due date cannot be earlier than invoice date.");
        }

        if (string.IsNullOrWhiteSpace(currencyCode))
        {
            throw new SalesDomainException("Currency code is required.");
        }

        var lineInputs = lines?.ToList() ?? [];
        if (lineInputs.Count == 0)
        {
            throw new SalesDomainException("Sales invoice must include at least one line.");
        }

        var invoice = new SalesInvoice
        {
            InvoiceNumber = invoiceNumber.Trim(),
            CustomerId = customerId,
            CustomerNameSnapshot = customerNameSnapshot.Trim(),
            SalesOrderId = salesOrderId,
            InvoiceDate = invoiceDate,
            DueDate = dueDate,
            CurrencyCode = currencyCode.Trim().ToUpperInvariant(),
            ReferenceNumber = string.IsNullOrWhiteSpace(referenceNumber) ? null : referenceNumber.Trim(),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            ReceivableAccountCode = string.IsNullOrWhiteSpace(receivableAccountCode) ? null : receivableAccountCode.Trim(),
            TaxAccountCode = string.IsNullOrWhiteSpace(taxAccountCode) ? null : taxAccountCode.Trim(),
            Status = SalesInvoiceStatus.Draft,
            PaidAmount = 0m
        };

        decimal subtotal = 0m;
        decimal discountTotal = 0m;
        decimal taxTotal = 0m;
        var lineNumber = 1;

        foreach (var input in lineInputs)
        {
            var line = SalesInvoiceLine.Create(invoice.Id, lineNumber++, input);
            invoice._lines.Add(line);
            subtotal += line.LineSubtotal;
            discountTotal += line.DiscountAmount;
            taxTotal += line.TaxAmount;
        }

        invoice.Subtotal = Math.Round(subtotal, 4, MidpointRounding.AwayFromZero);
        invoice.DiscountTotal = Math.Round(discountTotal, 4, MidpointRounding.AwayFromZero);
        invoice.TaxTotal = Math.Round(taxTotal, 4, MidpointRounding.AwayFromZero);
        invoice.GrandTotal = Math.Round(invoice.Subtotal + invoice.TaxTotal, 4, MidpointRounding.AwayFromZero);
        invoice.OutstandingAmount = invoice.GrandTotal;

        return invoice;
    }

    public void Submit(DateTimeOffset nowUtc)
    {
        if (Status != SalesInvoiceStatus.Draft)
        {
            throw new SalesDomainException(
                $"Cannot submit sales invoice in '{Status}' status.",
                SalesErrorKind.Conflict);
        }

        if (_lines.Count == 0)
        {
            throw new SalesDomainException("Sales invoice must contain at least one line before submitting.");
        }

        Status = SalesInvoiceStatus.Submitted;
        SubmittedAtUtc = nowUtc;
    }

    public void EnsureCanPost()
    {
        if (Status == SalesInvoiceStatus.Posted || PostedJournalId.HasValue)
        {
            throw new SalesDomainException(
                $"Sales invoice '{InvoiceNumber}' has already been posted.",
                SalesErrorKind.Conflict);
        }

        if (Status is not (SalesInvoiceStatus.Draft or SalesInvoiceStatus.Submitted))
        {
            throw new SalesDomainException(
                $"Cannot post sales invoice in '{Status}' status.",
                SalesErrorKind.Conflict);
        }

        if (GrandTotal <= 0m)
        {
            throw new SalesDomainException("Sales invoice grand total must be greater than zero to post.");
        }
    }

    public void MarkPosted(
        string receivableAccountCode,
        string? taxAccountCode,
        Guid journalEntryId,
        string journalNumber,
        DateTimeOffset nowUtc)
    {
        EnsureCanPost();

        if (string.IsNullOrWhiteSpace(receivableAccountCode))
        {
            throw new SalesDomainException("Receivable account code is required to post a sales invoice.");
        }

        if (TaxTotal > 0m && string.IsNullOrWhiteSpace(taxAccountCode))
        {
            throw new SalesDomainException("Tax account code is required when tax total is greater than zero.");
        }

        ReceivableAccountCode = receivableAccountCode.Trim();
        TaxAccountCode = string.IsNullOrWhiteSpace(taxAccountCode) ? null : taxAccountCode.Trim();
        PostedJournalId = journalEntryId;
        PostedJournalNumber = journalNumber;
        PostedAtUtc = nowUtc;
        Status = SalesInvoiceStatus.Posted;
    }

    public void Cancel(DateTimeOffset nowUtc)
    {
        if (Status is not (SalesInvoiceStatus.Draft or SalesInvoiceStatus.Submitted))
        {
            throw new SalesDomainException(
                $"Cannot cancel sales invoice in '{Status}' status.",
                SalesErrorKind.Conflict);
        }

        Status = SalesInvoiceStatus.Cancelled;
        CancelledAtUtc = nowUtc;
    }

    public void ApplyPayment(decimal amount)
    {
        if (Status is not (SalesInvoiceStatus.Posted or SalesInvoiceStatus.PartiallyPaid or SalesInvoiceStatus.Overdue))
        {
            throw new SalesDomainException(
                $"Cannot apply payment to sales invoice '{InvoiceNumber}' in '{Status}' status.",
                SalesErrorKind.Conflict);
        }

        if (amount <= 0m)
        {
            throw new SalesDomainException("Payment amount must be greater than zero.");
        }

        var applied = Math.Round(amount, 4, MidpointRounding.AwayFromZero);
        if (applied <= 0m)
        {
            throw new SalesDomainException("Payment amount must be greater than zero.");
        }

        if (applied > OutstandingAmount)
        {
            throw new SalesDomainException(
                $"Payment amount {applied} exceeds outstanding amount {OutstandingAmount} on invoice '{InvoiceNumber}'.",
                SalesErrorKind.Conflict);
        }

        PaidAmount = Math.Round(PaidAmount + applied, 4, MidpointRounding.AwayFromZero);
        OutstandingAmount = Math.Round(GrandTotal - PaidAmount, 4, MidpointRounding.AwayFromZero);
        if (OutstandingAmount <= 0m)
        {
            OutstandingAmount = 0m;
            Status = SalesInvoiceStatus.Paid;
        }
        else
        {
            Status = SalesInvoiceStatus.PartiallyPaid;
        }

        Version++;
    }

    public void ReversePayment(decimal amount)
    {
        if (amount <= 0m)
        {
            throw new SalesDomainException("Reversal amount must be greater than zero.");
        }

        var reversed = Math.Round(amount, 4, MidpointRounding.AwayFromZero);
        if (reversed > PaidAmount)
        {
            throw new SalesDomainException(
                $"Cannot reverse {reversed} on invoice '{InvoiceNumber}' because paid amount is only {PaidAmount}.",
                SalesErrorKind.Conflict);
        }

        PaidAmount = Math.Round(PaidAmount - reversed, 4, MidpointRounding.AwayFromZero);
        OutstandingAmount = Math.Round(GrandTotal - PaidAmount, 4, MidpointRounding.AwayFromZero);
        Status = PaidAmount == 0m ? SalesInvoiceStatus.Posted : SalesInvoiceStatus.PartiallyPaid;
        Version++;
    }
}

public sealed class SalesInvoiceLine : EntityBase
{
    private SalesInvoiceLine()
    {
    }

    public Guid SalesInvoiceId { get; private set; }

    public int LineNumber { get; private set; }

    public Guid? SalesOrderLineId { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductSku { get; private set; } = string.Empty;

    public string ProductName { get; private set; } = string.Empty;

    public string UnitAbbreviation { get; private set; } = string.Empty;

    public decimal Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal DiscountAmount { get; private set; }

    public decimal TaxRatePercent { get; private set; }

    public decimal LineSubtotal { get; private set; }

    public decimal TaxAmount { get; private set; }

    public decimal LineTotal { get; private set; }

    public string RevenueAccountCode { get; private set; } = string.Empty;

    internal static SalesInvoiceLine Create(Guid salesInvoiceId, int lineNumber, SalesInvoiceLineInput input)
    {
        if (input.ProductId == Guid.Empty)
        {
            throw new SalesDomainException("Product is required on every sales invoice line.");
        }

        if (input.Quantity <= 0m)
        {
            throw new SalesDomainException("Invoice line quantity must be greater than zero.");
        }

        if (input.UnitPrice < 0m)
        {
            throw new SalesDomainException("Unit price cannot be negative.");
        }

        if (input.DiscountAmount < 0m)
        {
            throw new SalesDomainException("Discount amount cannot be negative.");
        }

        if (input.TaxRatePercent < 0m)
        {
            throw new SalesDomainException("Tax rate cannot be negative.");
        }

        if (string.IsNullOrWhiteSpace(input.RevenueAccountCode))
        {
            throw new SalesDomainException("Revenue account code is required on every sales invoice line.");
        }

        var grossAmount = Math.Round(input.Quantity * input.UnitPrice, 4, MidpointRounding.AwayFromZero);
        var discount = Math.Round(input.DiscountAmount, 4, MidpointRounding.AwayFromZero);
        if (discount > grossAmount)
        {
            throw new SalesDomainException("Line discount amount cannot exceed gross line amount.");
        }

        var lineSubtotal = Math.Round(grossAmount - discount, 4, MidpointRounding.AwayFromZero);
        var taxAmount = Math.Round(lineSubtotal * (input.TaxRatePercent / 100m), 4, MidpointRounding.AwayFromZero);
        var lineTotal = Math.Round(lineSubtotal + taxAmount, 4, MidpointRounding.AwayFromZero);

        return new SalesInvoiceLine
        {
            SalesInvoiceId = salesInvoiceId,
            LineNumber = lineNumber,
            SalesOrderLineId = input.SalesOrderLineId,
            ProductId = input.ProductId,
            ProductSku = input.ProductSku.Trim(),
            ProductName = input.ProductName.Trim(),
            UnitAbbreviation = input.UnitAbbreviation.Trim(),
            Quantity = input.Quantity,
            UnitPrice = input.UnitPrice,
            DiscountAmount = discount,
            TaxRatePercent = input.TaxRatePercent,
            LineSubtotal = lineSubtotal,
            TaxAmount = taxAmount,
            LineTotal = lineTotal,
            RevenueAccountCode = input.RevenueAccountCode.Trim()
        };
    }
}
