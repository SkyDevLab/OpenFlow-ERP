using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Sales.Domain;

public enum CustomerPaymentStatus
{
    Draft = 1,
    Posted = 2,
    Reversed = 3,
    Cancelled = 4
}

public sealed record CustomerPaymentAllocationInput(
    Guid SalesInvoiceId,
    string InvoiceNumberSnapshot,
    decimal AllocatedAmount);

public sealed class CustomerPayment : EntityBase
{
    private readonly List<CustomerPaymentAllocation> _allocations = [];

    private CustomerPayment()
    {
    }

    public string PaymentNumber { get; private set; } = string.Empty;

    public Guid CustomerId { get; private set; }

    public string CustomerNameSnapshot { get; private set; } = string.Empty;

    public DateOnly PaymentDate { get; private set; }

    public string CurrencyCode { get; private set; } = string.Empty;

    public string PaymentMethod { get; private set; } = string.Empty;

    public string? ReferenceNumber { get; private set; }

    public string? Notes { get; private set; }

    public decimal Amount { get; private set; }

    public decimal AllocatedAmount { get; private set; }

    public decimal UnallocatedAmount { get; private set; }

    public string CashOrBankAccountCode { get; private set; } = string.Empty;

    public string? ReceivableAccountCode { get; private set; }

    public CustomerPaymentStatus Status { get; private set; }

    public Guid? PostedJournalId { get; private set; }

    public string? PostedJournalNumber { get; private set; }

    public DateTimeOffset? PostedAtUtc { get; private set; }

    public Guid? ReversedJournalId { get; private set; }

    public DateTimeOffset? ReversedAtUtc { get; private set; }

    public string? ReversalReason { get; private set; }

    public string? IdempotencyKey { get; private set; }

    public int Version { get; private set; } = 1;

    public IReadOnlyCollection<CustomerPaymentAllocation> Allocations => _allocations;

    public static CustomerPayment Create(
        string paymentNumber,
        Guid customerId,
        string customerNameSnapshot,
        DateOnly paymentDate,
        string currencyCode,
        string paymentMethod,
        string? referenceNumber,
        string? notes,
        decimal amount,
        string cashOrBankAccountCode,
        string? receivableAccountCode,
        string? idempotencyKey,
        IEnumerable<CustomerPaymentAllocationInput>? allocations = null)
    {
        if (string.IsNullOrWhiteSpace(paymentNumber))
        {
            throw new SalesDomainException("Payment number is required.");
        }

        if (customerId == Guid.Empty)
        {
            throw new SalesDomainException("Customer is required.");
        }

        if (string.IsNullOrWhiteSpace(currencyCode))
        {
            throw new SalesDomainException("Currency code is required.");
        }

        if (string.IsNullOrWhiteSpace(paymentMethod))
        {
            throw new SalesDomainException("Payment method is required.");
        }

        if (amount <= 0m)
        {
            throw new SalesDomainException("Payment amount must be greater than zero.");
        }

        var roundedAmount = Math.Round(amount, 4, MidpointRounding.AwayFromZero);
        if (roundedAmount <= 0m)
        {
            throw new SalesDomainException("Payment amount must be greater than zero.");
        }

        if (string.IsNullOrWhiteSpace(cashOrBankAccountCode))
        {
            throw new SalesDomainException("Cash or bank account code is required.");
        }

        var payment = new CustomerPayment
        {
            PaymentNumber = paymentNumber.Trim(),
            CustomerId = customerId,
            CustomerNameSnapshot = customerNameSnapshot.Trim(),
            PaymentDate = paymentDate,
            CurrencyCode = currencyCode.Trim().ToUpperInvariant(),
            PaymentMethod = paymentMethod.Trim(),
            ReferenceNumber = string.IsNullOrWhiteSpace(referenceNumber) ? null : referenceNumber.Trim(),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            Amount = roundedAmount,
            AllocatedAmount = 0m,
            UnallocatedAmount = roundedAmount,
            CashOrBankAccountCode = cashOrBankAccountCode.Trim(),
            ReceivableAccountCode = string.IsNullOrWhiteSpace(receivableAccountCode) ? null : receivableAccountCode.Trim(),
            Status = CustomerPaymentStatus.Draft,
            IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim(),
            Version = 1
        };

        if (allocations is not null)
        {
            payment.ReplaceDraftAllocations(allocations);
        }

        return payment;
    }

    public void SetDraftAllocations(IEnumerable<CustomerPaymentAllocationInput> allocations)
    {
        if (Status != CustomerPaymentStatus.Draft)
        {
            throw new SalesDomainException(
                $"Cannot replace allocations for payment '{PaymentNumber}' in '{Status}' status.",
                SalesErrorKind.Conflict);
        }

        ReplaceDraftAllocations(allocations);
        Version++;
    }

    public void AddPostedAllocations(IEnumerable<CustomerPaymentAllocationInput> allocations)
    {
        if (Status != CustomerPaymentStatus.Posted)
        {
            throw new SalesDomainException(
                $"Cannot apply additional allocations to payment '{PaymentNumber}' in '{Status}' status.",
                SalesErrorKind.Conflict);
        }

        var items = ValidateAllocationInputs(allocations, requireNonEmpty: true);
        var addedTotal = Math.Round(items.Sum(i => i.AllocatedAmount), 4, MidpointRounding.AwayFromZero);

        if (addedTotal > UnallocatedAmount)
        {
            throw new SalesDomainException(
                $"Total new allocations ({addedTotal}) exceed unallocated payment amount ({UnallocatedAmount}).",
                SalesErrorKind.Conflict);
        }

        foreach (var item in items)
        {
            var existing = _allocations.FirstOrDefault(a => a.SalesInvoiceId == item.SalesInvoiceId);
            if (existing is not null)
            {
                existing.AddAmount(item.AllocatedAmount);
            }
            else
            {
                _allocations.Add(CustomerPaymentAllocation.Create(
                    Id,
                    item.SalesInvoiceId,
                    item.InvoiceNumberSnapshot,
                    item.AllocatedAmount));
            }
        }

        AllocatedAmount = Math.Round(AllocatedAmount + addedTotal, 4, MidpointRounding.AwayFromZero);
        UnallocatedAmount = Math.Round(Amount - AllocatedAmount, 4, MidpointRounding.AwayFromZero);
        Version++;
    }

    public void EnsureCanPost()
    {
        if (Status == CustomerPaymentStatus.Posted || PostedJournalId.HasValue)
        {
            throw new SalesDomainException(
                $"Customer payment '{PaymentNumber}' has already been posted.",
                SalesErrorKind.Conflict);
        }

        if (Status != CustomerPaymentStatus.Draft)
        {
            throw new SalesDomainException(
                $"Cannot post customer payment '{PaymentNumber}' in '{Status}' status.",
                SalesErrorKind.Conflict);
        }

        if (Amount <= 0m)
        {
            throw new SalesDomainException("Payment amount must be greater than zero to post.");
        }

        if (AllocatedAmount > Amount)
        {
            throw new SalesDomainException(
                $"Allocated amount ({AllocatedAmount}) cannot exceed payment amount ({Amount}).",
                SalesErrorKind.Conflict);
        }
    }

    public void MarkPosted(
        string receivableAccountCode,
        Guid journalEntryId,
        string journalNumber,
        DateTimeOffset nowUtc)
    {
        EnsureCanPost();

        if (string.IsNullOrWhiteSpace(receivableAccountCode))
        {
            throw new SalesDomainException("Receivable account code is required to post a customer payment.");
        }

        ReceivableAccountCode = receivableAccountCode.Trim();
        PostedJournalId = journalEntryId;
        PostedJournalNumber = journalNumber;
        PostedAtUtc = nowUtc;
        Status = CustomerPaymentStatus.Posted;
        Version++;
    }

    public void EnsureCanReverse()
    {
        if (Status == CustomerPaymentStatus.Reversed || ReversedJournalId.HasValue)
        {
            throw new SalesDomainException(
                $"Customer payment '{PaymentNumber}' has already been reversed.",
                SalesErrorKind.Conflict);
        }

        if (Status != CustomerPaymentStatus.Posted || !PostedJournalId.HasValue)
        {
            throw new SalesDomainException(
                $"Cannot reverse customer payment '{PaymentNumber}' in '{Status}' status.",
                SalesErrorKind.Conflict);
        }
    }

    public void MarkReversed(Guid reversalJournalId, string reason, DateTimeOffset nowUtc)
    {
        EnsureCanReverse();

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new SalesDomainException("Reversal reason is required.");
        }

        ReversedJournalId = reversalJournalId;
        ReversalReason = reason.Trim();
        ReversedAtUtc = nowUtc;
        Status = CustomerPaymentStatus.Reversed;
        Version++;
    }

    public void Cancel()
    {
        if (Status != CustomerPaymentStatus.Draft)
        {
            throw new SalesDomainException(
                $"Cannot cancel customer payment '{PaymentNumber}' in '{Status}' status.",
                SalesErrorKind.Conflict);
        }

        Status = CustomerPaymentStatus.Cancelled;
        Version++;
    }

    private void ReplaceDraftAllocations(IEnumerable<CustomerPaymentAllocationInput> allocations)
    {
        var items = ValidateAllocationInputs(allocations, requireNonEmpty: false);
        var total = Math.Round(items.Sum(i => i.AllocatedAmount), 4, MidpointRounding.AwayFromZero);

        if (total > Amount)
        {
            throw new SalesDomainException(
                $"Total allocated amount ({total}) cannot exceed payment amount ({Amount}).",
                SalesErrorKind.Conflict);
        }

        _allocations.Clear();
        foreach (var item in items)
        {
            _allocations.Add(CustomerPaymentAllocation.Create(
                Id,
                item.SalesInvoiceId,
                item.InvoiceNumberSnapshot,
                item.AllocatedAmount));
        }

        AllocatedAmount = total;
        UnallocatedAmount = Math.Round(Amount - total, 4, MidpointRounding.AwayFromZero);
    }

    private static List<CustomerPaymentAllocationInput> ValidateAllocationInputs(
        IEnumerable<CustomerPaymentAllocationInput> allocations,
        bool requireNonEmpty)
    {
        var items = allocations?.ToList() ?? [];
        if (requireNonEmpty && items.Count == 0)
        {
            throw new SalesDomainException("At least one invoice allocation is required.");
        }

        if (items.Select(i => i.SalesInvoiceId).Distinct().Count() != items.Count)
        {
            throw new SalesDomainException("Duplicate sales invoice IDs are not allowed in a single allocation request.");
        }

        var normalized = new List<CustomerPaymentAllocationInput>(items.Count);
        foreach (var item in items)
        {
            if (item.SalesInvoiceId == Guid.Empty)
            {
                throw new SalesDomainException("Sales invoice ID is required on every allocation.");
            }

            if (item.AllocatedAmount <= 0m)
            {
                throw new SalesDomainException("Allocation amount must be greater than zero.");
            }

            var rounded = Math.Round(item.AllocatedAmount, 4, MidpointRounding.AwayFromZero);
            if (rounded <= 0m)
            {
                throw new SalesDomainException("Allocation amount must be greater than zero.");
            }

            normalized.Add(item with { AllocatedAmount = rounded });
        }

        return normalized;
    }
}

public sealed class CustomerPaymentAllocation : EntityBase
{
    private CustomerPaymentAllocation()
    {
    }

    public Guid CustomerPaymentId { get; private set; }

    public Guid SalesInvoiceId { get; private set; }

    public string InvoiceNumberSnapshot { get; private set; } = string.Empty;

    public decimal AllocatedAmount { get; private set; }

    internal static CustomerPaymentAllocation Create(
        Guid customerPaymentId,
        Guid salesInvoiceId,
        string invoiceNumberSnapshot,
        decimal allocatedAmount)
    {
        return new CustomerPaymentAllocation
        {
            CustomerPaymentId = customerPaymentId,
            SalesInvoiceId = salesInvoiceId,
            InvoiceNumberSnapshot = invoiceNumberSnapshot.Trim(),
            AllocatedAmount = Math.Round(allocatedAmount, 4, MidpointRounding.AwayFromZero)
        };
    }

    internal void AddAmount(decimal amount)
    {
        AllocatedAmount = Math.Round(AllocatedAmount + amount, 4, MidpointRounding.AwayFromZero);
    }
}
