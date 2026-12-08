using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Purchasing.Domain;

public enum PurchaseBillStatus
{
    Draft = 1,
    Submitted = 2,
    Posted = 3,
    PartiallyPaid = 4,
    Paid = 5,
    Overdue = 6,
    Cancelled = 7
}

public sealed class PurchaseBill : EntityBase
{
    private readonly List<PurchaseBillLine> _lines = [];

    private PurchaseBill()
    {
    }

    private PurchaseBill(
        string billNumber,
        Guid supplierId,
        string supplierName,
        Guid? purchaseOrderId,
        Guid? goodsReceiptId,
        string supplierInvoiceNumber,
        DateOnly billDate,
        DateOnly dueDate,
        string currencyCode,
        string? payableAccountCode,
        string? taxAccountCode,
        string? notes)
    {
        BillNumber = billNumber;
        SupplierId = supplierId;
        SupplierName = supplierName;
        PurchaseOrderId = purchaseOrderId;
        GoodsReceiptId = goodsReceiptId;
        SupplierInvoiceNumber = supplierInvoiceNumber;
        BillDate = billDate;
        DueDate = dueDate;
        CurrencyCode = currencyCode;
        PayableAccountCode = payableAccountCode;
        TaxAccountCode = taxAccountCode;
        Notes = notes;
        Status = PurchaseBillStatus.Draft;
        PaidAmount = 0m;
        Version = 1;
    }

    public string BillNumber { get; private set; } = string.Empty;

    public Guid SupplierId { get; private set; }

    public string SupplierName { get; private set; } = string.Empty;

    public Guid? PurchaseOrderId { get; private set; }

    public Guid? GoodsReceiptId { get; private set; }

    public string SupplierInvoiceNumber { get; private set; } = string.Empty;

    public DateOnly BillDate { get; private set; }

    public DateOnly DueDate { get; private set; }

    public string CurrencyCode { get; private set; } = "USD";

    public string? Notes { get; private set; }

    public string? PayableAccountCode { get; private set; }

    public string? TaxAccountCode { get; private set; }

    public PurchaseBillStatus Status { get; private set; }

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

    public long Version { get; private set; }

    public IReadOnlyCollection<PurchaseBillLine> Lines => _lines;

    public static string NormalizeSupplierInvoiceNumber(string supplierInvoiceNumber)
    {
        if (string.IsNullOrWhiteSpace(supplierInvoiceNumber))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Supplier invoice number is required.");
        }

        var normalized = supplierInvoiceNumber.Trim().ToUpperInvariant();
        if (normalized.Length > 100)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Supplier invoice number must be at most 100 characters.");
        }

        return normalized;
    }

    public static PurchaseBill Create(
        string billNumber,
        Guid supplierId,
        string supplierName,
        Guid? purchaseOrderId,
        Guid? goodsReceiptId,
        string supplierInvoiceNumber,
        DateOnly billDate,
        DateOnly dueDate,
        string? currencyCode,
        string? payableAccountCode,
        string? taxAccountCode,
        string? notes,
        IEnumerable<PurchaseBillLineInputData> lines)
    {
        if (string.IsNullOrWhiteSpace(billNumber))
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Bill number is required.");
        }

        if (supplierId == Guid.Empty)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Supplier is required.");
        }

        if (string.IsNullOrWhiteSpace(supplierName))
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Supplier name is required.");
        }

        var normalizedInvoiceNumber = NormalizeSupplierInvoiceNumber(supplierInvoiceNumber);

        if (dueDate < billDate)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Due date cannot be earlier than bill date.");
        }

        var normalizedCurrency = string.IsNullOrWhiteSpace(currencyCode)
            ? "USD"
            : currencyCode.Trim().ToUpperInvariant();

        if (normalizedCurrency.Length != 3)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Currency code must be 3 letters.");
        }

        var normalizedPayableAccount = NormalizeOptionalAccountCode(payableAccountCode, "Payable account code");
        var normalizedTaxAccount = NormalizeOptionalAccountCode(taxAccountCode, "Tax account code");
        var normalizedNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (normalizedNotes is { Length: > 1000 })
        {
            normalizedNotes = normalizedNotes[..1000];
        }

        var bill = new PurchaseBill(
            billNumber.Trim(),
            supplierId,
            supplierName.Trim(),
            purchaseOrderId,
            goodsReceiptId,
            normalizedInvoiceNumber,
            billDate,
            dueDate,
            normalizedCurrency,
            normalizedPayableAccount,
            normalizedTaxAccount,
            normalizedNotes);

        bill.SetLinesInternal(lines);
        return bill;
    }

    public void Submit(DateTimeOffset submittedAtUtc)
    {
        if (Status != PurchaseBillStatus.Draft)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Purchase bill {BillNumber} cannot be submitted from status {Status}.");
        }

        if (_lines.Count == 0)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Purchase bill must have at least one line before submitting.");
        }

        Status = PurchaseBillStatus.Submitted;
        SubmittedAtUtc = submittedAtUtc;
        Version++;
    }

    public void EnsureCanPost()
    {
        if (Status is not (PurchaseBillStatus.Draft or PurchaseBillStatus.Submitted))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Purchase bill {BillNumber} cannot be posted from status {Status}.");
        }

        if (_lines.Count == 0)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Purchase bill must have at least one line before posting.");
        }
    }

    public void MarkPosted(
        string payableAccountCode,
        string? taxAccountCode,
        Guid journalId,
        string journalNumber,
        DateTimeOffset postedAtUtc)
    {
        EnsureCanPost();

        var normalizedPayable = NormalizeOptionalAccountCode(payableAccountCode, "Payable account code")
            ?? throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Payable account code is required to post a purchase bill.");

        var normalizedTax = NormalizeOptionalAccountCode(taxAccountCode, "Tax account code");
        if (TaxTotal > 0m && string.IsNullOrWhiteSpace(normalizedTax))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Tax account code is required when tax total is greater than zero.");
        }

        if (journalId == Guid.Empty || string.IsNullOrWhiteSpace(journalNumber))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Posted journal reference is required.");
        }

        PayableAccountCode = normalizedPayable;
        TaxAccountCode = normalizedTax;
        PostedJournalId = journalId;
        PostedJournalNumber = journalNumber.Trim();
        PostedAtUtc = postedAtUtc;
        Status = PurchaseBillStatus.Posted;
        Version++;
    }

    public void Cancel(DateTimeOffset cancelledAtUtc)
    {
        if (Status is not (PurchaseBillStatus.Draft or PurchaseBillStatus.Submitted))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Purchase bill {BillNumber} cannot be cancelled from status {Status}.");
        }

        Status = PurchaseBillStatus.Cancelled;
        CancelledAtUtc = cancelledAtUtc;
        Version++;
    }

    public void ApplyPayment(decimal amount)
    {
        if (Status is not (PurchaseBillStatus.Posted or PurchaseBillStatus.PartiallyPaid or PurchaseBillStatus.Overdue))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Cannot apply payment to purchase bill {BillNumber} in status {Status}.");
        }

        var rounded = decimal.Round(amount, 4, MidpointRounding.AwayFromZero);
        if (rounded <= 0m)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Payment allocation amount must be greater than zero.");
        }

        if (rounded > OutstandingAmount)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Payment allocation ({rounded}) exceeds outstanding amount ({OutstandingAmount}) on purchase bill {BillNumber}.");
        }

        PaidAmount = decimal.Round(PaidAmount + rounded, 4, MidpointRounding.AwayFromZero);
        OutstandingAmount = decimal.Round(GrandTotal - PaidAmount, 4, MidpointRounding.AwayFromZero);
        Status = OutstandingAmount == 0m ? PurchaseBillStatus.Paid : PurchaseBillStatus.PartiallyPaid;
        Version++;
    }

    public void ReversePayment(decimal amount)
    {
        if (Status is not (PurchaseBillStatus.PartiallyPaid or PurchaseBillStatus.Paid))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Cannot reverse payment on purchase bill {BillNumber} in status {Status}.");
        }

        var rounded = decimal.Round(amount, 4, MidpointRounding.AwayFromZero);
        if (rounded <= 0m)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Reversal amount must be greater than zero.");
        }

        if (rounded > PaidAmount)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Reversal amount ({rounded}) exceeds paid amount ({PaidAmount}) on purchase bill {BillNumber}.");
        }

        PaidAmount = decimal.Round(PaidAmount - rounded, 4, MidpointRounding.AwayFromZero);
        OutstandingAmount = decimal.Round(GrandTotal - PaidAmount, 4, MidpointRounding.AwayFromZero);
        Status = PaidAmount == 0m ? PurchaseBillStatus.Posted : PurchaseBillStatus.PartiallyPaid;
        Version++;
    }

    private void SetLinesInternal(IEnumerable<PurchaseBillLineInputData> lines)
    {
        var list = lines.ToList();
        if (list.Count == 0)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Purchase bill must contain at least one line.");
        }

        _lines.Clear();
        var lineNumber = 1;
        foreach (var item in list)
        {
            _lines.Add(new PurchaseBillLine(
                Id,
                lineNumber++,
                item.PurchaseOrderLineId,
                item.GoodsReceiptLineId,
                item.ProductId,
                item.ProductSku,
                item.ProductName,
                item.UnitAbbreviation,
                item.Quantity,
                item.UnitPrice,
                item.DiscountAmount,
                item.TaxRatePercent,
                item.ExpenseAccountCode));
        }

        DiscountTotal = decimal.Round(_lines.Sum(l => l.DiscountAmount), 4, MidpointRounding.AwayFromZero);
        Subtotal = decimal.Round(_lines.Sum(l => l.LineSubtotal), 4, MidpointRounding.AwayFromZero);
        TaxTotal = decimal.Round(_lines.Sum(l => l.TaxAmount), 4, MidpointRounding.AwayFromZero);
        GrandTotal = decimal.Round(Subtotal + TaxTotal, 4, MidpointRounding.AwayFromZero);
        PaidAmount = 0m;
        OutstandingAmount = GrandTotal;
    }

    private static string? NormalizeOptionalAccountCode(string? accountCode, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(accountCode))
        {
            return null;
        }

        var normalized = accountCode.Trim().ToUpperInvariant();
        if (normalized.Length > 64)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                $"{fieldName} must be at most 64 characters.");
        }

        return normalized;
    }
}

public sealed record PurchaseBillLineInputData(
    Guid? PurchaseOrderLineId,
    Guid? GoodsReceiptLineId,
    Guid ProductId,
    string ProductSku,
    string ProductName,
    string UnitAbbreviation,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    decimal TaxRatePercent,
    string ExpenseAccountCode);

public sealed class PurchaseBillLine : EntityBase
{
    private PurchaseBillLine()
    {
    }

    internal PurchaseBillLine(
        Guid purchaseBillId,
        int lineNumber,
        Guid? purchaseOrderLineId,
        Guid? goodsReceiptLineId,
        Guid productId,
        string productSku,
        string productName,
        string unitAbbreviation,
        decimal quantity,
        decimal unitPrice,
        decimal discountAmount,
        decimal taxRatePercent,
        string expenseAccountCode)
    {
        if (lineNumber <= 0)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Line number must be positive.");
        }

        if (productId == Guid.Empty)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Product is required on bill line.");
        }

        if (quantity <= 0m)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Bill line quantity must be greater than zero.");
        }

        if (unitPrice < 0m)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Unit price cannot be negative.");
        }

        if (discountAmount < 0m)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Discount amount cannot be negative.");
        }

        if (taxRatePercent < 0m || taxRatePercent > 100m)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Tax rate must be between 0 and 100.");
        }

        if (string.IsNullOrWhiteSpace(expenseAccountCode))
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Expense account code is required on each bill line.");
        }

        var normalizedExpenseCode = expenseAccountCode.Trim().ToUpperInvariant();
        if (normalizedExpenseCode.Length > 64)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Expense account code must be at most 64 characters.");
        }

        var roundedQty = decimal.Round(quantity, 6, MidpointRounding.AwayFromZero);
        var roundedPrice = decimal.Round(unitPrice, 6, MidpointRounding.AwayFromZero);
        var roundedDiscount = decimal.Round(discountAmount, 4, MidpointRounding.AwayFromZero);
        var grossAmount = decimal.Round(roundedQty * roundedPrice, 4, MidpointRounding.AwayFromZero);

        if (roundedDiscount > grossAmount)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                $"Discount amount ({roundedDiscount}) cannot exceed line gross amount ({grossAmount}).");
        }

        var roundedTaxRate = decimal.Round(taxRatePercent, 4, MidpointRounding.AwayFromZero);
        var lineSubtotal = decimal.Round(grossAmount - roundedDiscount, 4, MidpointRounding.AwayFromZero);
        var taxAmount = decimal.Round(lineSubtotal * (roundedTaxRate / 100m), 4, MidpointRounding.AwayFromZero);
        var lineTotal = decimal.Round(lineSubtotal + taxAmount, 4, MidpointRounding.AwayFromZero);

        PurchaseBillId = purchaseBillId;
        LineNumber = lineNumber;
        PurchaseOrderLineId = purchaseOrderLineId;
        GoodsReceiptLineId = goodsReceiptLineId;
        ProductId = productId;
        ProductSku = productSku;
        ProductName = productName;
        UnitAbbreviation = unitAbbreviation;
        Quantity = roundedQty;
        UnitPrice = roundedPrice;
        DiscountAmount = roundedDiscount;
        TaxRatePercent = roundedTaxRate;
        LineSubtotal = lineSubtotal;
        TaxAmount = taxAmount;
        LineTotal = lineTotal;
        ExpenseAccountCode = normalizedExpenseCode;
    }

    public Guid PurchaseBillId { get; private set; }

    public int LineNumber { get; private set; }

    public Guid? PurchaseOrderLineId { get; private set; }

    public Guid? GoodsReceiptLineId { get; private set; }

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

    public string ExpenseAccountCode { get; private set; } = string.Empty;
}
