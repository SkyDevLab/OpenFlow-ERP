using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Purchasing.Domain;

public enum SupplierPaymentStatus
{
    Draft = 1,
    Posted = 2,
    Reversed = 3,
    Cancelled = 4
}

public sealed record SupplierPaymentAllocationInputData(
    Guid PurchaseBillId,
    string BillNumberSnapshot,
    decimal AllocatedAmount);

public sealed class SupplierPayment : EntityBase
{
    private readonly List<SupplierPaymentAllocation> _allocations = [];

    private SupplierPayment()
    {
    }

    private SupplierPayment(
        string paymentNumber,
        Guid supplierId,
        string supplierNameSnapshot,
        DateOnly paymentDate,
        string currencyCode,
        string paymentMethod,
        string? referenceNumber,
        string? notes,
        decimal amount,
        string cashOrBankAccountCode,
        string? payableAccountCode,
        string? idempotencyKey)
    {
        PaymentNumber = paymentNumber;
        SupplierId = supplierId;
        SupplierNameSnapshot = supplierNameSnapshot;
        PaymentDate = paymentDate;
        CurrencyCode = currencyCode;
        PaymentMethod = paymentMethod;
        ReferenceNumber = referenceNumber;
        Notes = notes;
        Amount = amount;
        AllocatedAmount = 0m;
        UnallocatedAmount = amount;
        CashOrBankAccountCode = cashOrBankAccountCode;
        PayableAccountCode = payableAccountCode;
        Status = SupplierPaymentStatus.Draft;
        IdempotencyKey = idempotencyKey;
        Version = 1;
    }

    public string PaymentNumber { get; private set; } = string.Empty;

    public Guid SupplierId { get; private set; }

    public string SupplierNameSnapshot { get; private set; } = string.Empty;

    public DateOnly PaymentDate { get; private set; }

    public string CurrencyCode { get; private set; } = "USD";

    public string PaymentMethod { get; private set; } = string.Empty;

    public string? ReferenceNumber { get; private set; }

    public string? Notes { get; private set; }

    public decimal Amount { get; private set; }

    public decimal AllocatedAmount { get; private set; }

    public decimal UnallocatedAmount { get; private set; }

    public string CashOrBankAccountCode { get; private set; } = string.Empty;

    public string? PayableAccountCode { get; private set; }

    public SupplierPaymentStatus Status { get; private set; }

    public Guid? PostedJournalId { get; private set; }

    public string? PostedJournalNumber { get; private set; }

    public DateTimeOffset? PostedAtUtc { get; private set; }

    public Guid? ReversedJournalId { get; private set; }

    public DateTimeOffset? ReversedAtUtc { get; private set; }

    public string? ReversalReason { get; private set; }

    public string? IdempotencyKey { get; private set; }

    public long Version { get; private set; }

    public IReadOnlyCollection<SupplierPaymentAllocation> Allocations => _allocations;

    public static SupplierPayment Create(
        string paymentNumber,
        Guid supplierId,
        string supplierNameSnapshot,
        DateOnly paymentDate,
        string? currencyCode,
        string paymentMethod,
        string? referenceNumber,
        string? notes,
        decimal amount,
        string cashOrBankAccountCode,
        string? payableAccountCode,
        string? idempotencyKey)
    {
        if (string.IsNullOrWhiteSpace(paymentNumber))
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Payment number is required.");
        }

        if (supplierId == Guid.Empty)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Supplier is required.");
        }

        if (string.IsNullOrWhiteSpace(supplierNameSnapshot))
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Supplier name is required.");
        }

        var normalizedCurrency = string.IsNullOrWhiteSpace(currencyCode)
            ? "USD"
            : currencyCode.Trim().ToUpperInvariant();

        if (normalizedCurrency.Length != 3)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Currency code must be 3 letters.");
        }

        if (string.IsNullOrWhiteSpace(paymentMethod))
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Payment method is required.");
        }

        var normalizedMethod = paymentMethod.Trim();
        if (normalizedMethod.Length > 64)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Payment method must be at most 64 characters.");
        }

        var roundedAmount = decimal.Round(amount, 4, MidpointRounding.AwayFromZero);
        if (roundedAmount <= 0m)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Payment amount must be greater than zero.");
        }

        var normalizedCashAccount = NormalizeRequiredAccountCode(cashOrBankAccountCode, "Cash or bank account code");
        var normalizedPayableAccount = NormalizeOptionalAccountCode(payableAccountCode, "Payable account code");

        var normalizedReference = string.IsNullOrWhiteSpace(referenceNumber) ? null : referenceNumber.Trim();
        if (normalizedReference is { Length: > 100 })
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Reference number must be at most 100 characters.");
        }

        var normalizedNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (normalizedNotes is { Length: > 1000 })
        {
            normalizedNotes = normalizedNotes[..1000];
        }

        var normalizedIdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
        if (normalizedIdempotencyKey is { Length: > 128 })
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Idempotency key must be at most 128 characters.");
        }

        return new SupplierPayment(
            paymentNumber.Trim(),
            supplierId,
            supplierNameSnapshot.Trim(),
            paymentDate,
            normalizedCurrency,
            normalizedMethod,
            normalizedReference,
            normalizedNotes,
            roundedAmount,
            normalizedCashAccount,
            normalizedPayableAccount,
            normalizedIdempotencyKey);
    }

    public void SetAllocations(IEnumerable<SupplierPaymentAllocationInputData> allocations)
    {
        if (Status != SupplierPaymentStatus.Draft)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Cannot modify allocations on supplier payment {PaymentNumber} in status {Status}.");
        }

        var list = allocations.ToList();
        var seenBills = new HashSet<Guid>();
        var newAllocations = new List<SupplierPaymentAllocation>(list.Count);
        var totalAllocated = 0m;

        foreach (var item in list)
        {
            if (item.PurchaseBillId == Guid.Empty)
            {
                throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Purchase bill ID is required on allocation.");
            }

            if (!seenBills.Add(item.PurchaseBillId))
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.Validation,
                    $"Duplicate allocation for purchase bill {item.PurchaseBillId}.");
            }

            var roundedAllocation = decimal.Round(item.AllocatedAmount, 4, MidpointRounding.AwayFromZero);
            if (roundedAllocation <= 0m)
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.Validation,
                    "Allocated amount must be greater than zero.");
            }

            totalAllocated = decimal.Round(totalAllocated + roundedAllocation, 4, MidpointRounding.AwayFromZero);
            newAllocations.Add(new SupplierPaymentAllocation(
                Id,
                item.PurchaseBillId,
                item.BillNumberSnapshot,
                roundedAllocation));
        }

        if (totalAllocated > Amount)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                $"Total allocated amount ({totalAllocated}) cannot exceed payment amount ({Amount}).");
        }

        _allocations.Clear();
        _allocations.AddRange(newAllocations);
        AllocatedAmount = totalAllocated;
        UnallocatedAmount = decimal.Round(Amount - totalAllocated, 4, MidpointRounding.AwayFromZero);
        Version++;
    }

    public void EnsureCanPost()
    {
        if (Status != SupplierPaymentStatus.Draft)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Supplier payment {PaymentNumber} cannot be posted from status {Status}.");
        }

        if (Amount <= 0m)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                $"Supplier payment {PaymentNumber} must have an amount greater than zero.");
        }
    }

    public void MarkPosted(
        string payableAccountCode,
        Guid journalId,
        string journalNumber,
        DateTimeOffset postedAtUtc)
    {
        EnsureCanPost();

        var normalizedPayable = NormalizeRequiredAccountCode(payableAccountCode, "Payable account code");
        if (journalId == Guid.Empty || string.IsNullOrWhiteSpace(journalNumber))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Posted journal reference is required.");
        }

        PayableAccountCode = normalizedPayable;
        PostedJournalId = journalId;
        PostedJournalNumber = journalNumber.Trim();
        PostedAtUtc = postedAtUtc;
        Status = SupplierPaymentStatus.Posted;
        Version++;
    }

    public void EnsureCanReverse()
    {
        if (Status != SupplierPaymentStatus.Posted)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Supplier payment {PaymentNumber} cannot be reversed from status {Status}.");
        }

        if (!PostedJournalId.HasValue)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Supplier payment {PaymentNumber} does not have a posted journal to reverse.");
        }
    }

    public void MarkReversed(Guid reversedJournalId, string reason, DateTimeOffset reversedAtUtc)
    {
        EnsureCanReverse();

        if (reversedJournalId == Guid.Empty)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Reversed journal ID is required.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Reversal reason is required.");
        }

        var normalizedReason = reason.Trim();
        if (normalizedReason.Length > 500)
        {
            normalizedReason = normalizedReason[..500];
        }

        ReversedJournalId = reversedJournalId;
        ReversedAtUtc = reversedAtUtc;
        ReversalReason = normalizedReason;
        Status = SupplierPaymentStatus.Reversed;
        Version++;
    }

    public void Cancel()
    {
        if (Status != SupplierPaymentStatus.Draft)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Supplier payment {PaymentNumber} cannot be cancelled from status {Status}.");
        }

        Status = SupplierPaymentStatus.Cancelled;
        Version++;
    }

    private static string NormalizeRequiredAccountCode(string accountCode, string fieldName)
    {
        return NormalizeOptionalAccountCode(accountCode, fieldName)
            ?? throw new PurchasingDomainException(PurchasingErrorKind.Validation, $"{fieldName} is required.");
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

public sealed class SupplierPaymentAllocation : EntityBase
{
    private SupplierPaymentAllocation()
    {
    }

    internal SupplierPaymentAllocation(
        Guid supplierPaymentId,
        Guid purchaseBillId,
        string billNumberSnapshot,
        decimal allocatedAmount)
    {
        if (supplierPaymentId == Guid.Empty)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Supplier payment ID is required.");
        }

        if (purchaseBillId == Guid.Empty)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Purchase bill ID is required.");
        }

        if (string.IsNullOrWhiteSpace(billNumberSnapshot))
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Bill number snapshot is required.");
        }

        var roundedAmount = decimal.Round(allocatedAmount, 4, MidpointRounding.AwayFromZero);
        if (roundedAmount <= 0m)
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, "Allocated amount must be greater than zero.");
        }

        SupplierPaymentId = supplierPaymentId;
        PurchaseBillId = purchaseBillId;
        BillNumberSnapshot = billNumberSnapshot.Trim();
        AllocatedAmount = roundedAmount;
    }

    public Guid SupplierPaymentId { get; private set; }

    public Guid PurchaseBillId { get; private set; }

    public string BillNumberSnapshot { get; private set; } = string.Empty;

    public decimal AllocatedAmount { get; private set; }
}
