using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Modules.Accounting.Contracts;
using OpenFlowErp.Modules.Organization.Contracts;
using OpenFlowErp.Modules.Sales.Domain;
using OpenFlowErp.Modules.Sales.Persistence;

namespace OpenFlowErp.Modules.Sales.Application;

internal sealed class CustomerPaymentService
{
    private readonly SalesDbContext _db;
    private readonly IOrganizationQueryService _organizationQuery;
    private readonly INumberSequenceService _numberSequences;
    private readonly IAccountingQueryService _accountingQuery;
    private readonly IAccountingPostingService _accountingPosting;
    private readonly IModuleTransactionCoordinator _transactionCoordinator;
    private readonly TimeProvider _timeProvider;

    public CustomerPaymentService(
        SalesDbContext db,
        IOrganizationQueryService organizationQuery,
        INumberSequenceService numberSequences,
        IAccountingQueryService accountingQuery,
        IAccountingPostingService accountingPosting,
        IModuleTransactionCoordinator transactionCoordinator,
        TimeProvider timeProvider)
    {
        _db = db;
        _organizationQuery = organizationQuery;
        _numberSequences = numberSequences;
        _accountingQuery = accountingQuery;
        _accountingPosting = accountingPosting;
        _transactionCoordinator = transactionCoordinator;
        _timeProvider = timeProvider;
    }

    public async Task<PagedResult<CustomerPaymentSummaryDto>> GetPaymentsAsync(
        Guid? customerId,
        CustomerPaymentStatus? status,
        string? search,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        var query = _db.CustomerPayments.AsNoTracking();

        if (customerId.HasValue)
        {
            query = query.Where(p => p.CustomerId == customerId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(p => p.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(p =>
                p.PaymentNumber.ToLower().Contains(term) ||
                p.CustomerNameSnapshot.ToLower().Contains(term) ||
                (p.ReferenceNumber != null && p.ReferenceNumber.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(p => p.PaymentDate)
            .ThenByDescending(p => p.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<CustomerPaymentSummaryDto>(
            items.Select(p => p.ToSummaryDto()).ToList(),
            page,
            pageSize,
            totalCount);
    }

    public async Task<CustomerPaymentDetailDto?> GetPaymentByIdAsync(Guid id, CancellationToken ct = default)
    {
        var payment = await _db.CustomerPayments
            .AsNoTracking()
            .Include(p => p.Allocations)
            .FirstOrDefaultAsync(p => p.Id == id, ct);

        return payment?.ToDetailDto();
    }

    public async Task<CustomerPaymentDetailDto> CreatePaymentAsync(
        CreateCustomerPaymentRequest request,
        string? idempotencyKey,
        CancellationToken ct = default)
    {
        var normalizedKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
        if (normalizedKey is not null)
        {
            var existing = await _db.CustomerPayments
                .AsNoTracking()
                .Include(p => p.Allocations)
                .FirstOrDefaultAsync(p => p.IdempotencyKey == normalizedKey, ct);

            if (existing is not null)
            {
                return existing.ToDetailDto();
            }
        }

        var customer = await _db.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.CustomerId, ct)
            ?? throw new SalesDomainException("Customer not found.", SalesErrorKind.NotFound);

        if (!customer.IsActive)
        {
            throw new SalesDomainException("Cannot create a payment for an inactive customer.", SalesErrorKind.Conflict);
        }

        await ValidatePostableAccountAsync(request.CashOrBankAccountCode, "Cash or bank account", ct);

        if (!string.IsNullOrWhiteSpace(request.ReceivableAccountCode))
        {
            await ValidatePostableAccountAsync(request.ReceivableAccountCode, "Receivable account", ct);
        }

        var currencyCode = await SalesDocumentHelper.ResolveCurrencyCodeAsync(_organizationQuery, request.CurrencyCode, ct);

        List<CustomerPaymentAllocationInput>? allocationInputs = null;
        if (request.Allocations is { Count: > 0 })
        {
            var invoices = await LoadAndValidateAllocationInvoicesAsync(customer.Id, currencyCode, request.Allocations, track: false, ct);
            allocationInputs = BuildAllocationInputs(request.Allocations, invoices);
        }

        var paymentNumber = await SalesDocumentHelper.AllocateNumberAsync(_numberSequences, "CPAY", request.PaymentDate, ct);

        var payment = CustomerPayment.Create(
            paymentNumber,
            customer.Id,
            customer.Name,
            request.PaymentDate,
            currencyCode,
            request.PaymentMethod,
            request.ReferenceNumber,
            request.Notes,
            request.Amount,
            request.CashOrBankAccountCode,
            request.ReceivableAccountCode,
            normalizedKey,
            allocationInputs);

        _db.CustomerPayments.Add(payment);
        await _db.SaveChangesAsync(ct);

        return payment.ToDetailDto();
    }

    public async Task<CustomerPaymentDetailDto> AllocateAsync(
        Guid paymentId,
        AllocateCustomerPaymentRequest request,
        CancellationToken ct = default)
    {
        var requestedAllocations = request?.Allocations ?? [];

        var payment = await _db.CustomerPayments
            .Include(p => p.Allocations)
            .FirstOrDefaultAsync(p => p.Id == paymentId, ct)
            ?? throw new SalesDomainException("Customer payment not found.", SalesErrorKind.NotFound);

        if (payment.Status == CustomerPaymentStatus.Draft)
        {
            var existingAllocationIds = payment.Allocations.Select(a => a.Id).ToHashSet();
            var invoices = requestedAllocations.Count > 0
                ? await LoadAndValidateAllocationInvoicesAsync(payment.CustomerId, payment.CurrencyCode, requestedAllocations, track: false, ct)
                : new Dictionary<Guid, SalesInvoice>();

            var inputs = BuildAllocationInputs(requestedAllocations, invoices);
            payment.SetDraftAllocations(inputs);
            MarkNewAllocationsAdded(payment, existingAllocationIds);

            await SaveWithConcurrencyGuardAsync(ct);
            return payment.ToDetailDto();
        }

        if (payment.Status == CustomerPaymentStatus.Posted)
        {
            if (requestedAllocations.Count == 0)
            {
                throw new SalesDomainException("At least one invoice allocation is required.");
            }

            await using var tx = await _transactionCoordinator.BeginTransactionAsync(ct);

            var existingAllocationIds = payment.Allocations.Select(a => a.Id).ToHashSet();
            var invoices = await LoadAndValidateAllocationInvoicesAsync(payment.CustomerId, payment.CurrencyCode, requestedAllocations, track: true, ct);
            var inputs = BuildAllocationInputs(requestedAllocations, invoices);

            payment.AddPostedAllocations(inputs);
            MarkNewAllocationsAdded(payment, existingAllocationIds);

            foreach (var input in inputs)
            {
                invoices[input.SalesInvoiceId].ApplyPayment(input.AllocatedAmount);
            }

            await SaveWithConcurrencyGuardAsync(ct);
            await tx.CommitAsync(ct);

            return payment.ToDetailDto();
        }

        throw new SalesDomainException(
            $"Cannot allocate payment '{payment.PaymentNumber}' in '{payment.Status}' status.",
            SalesErrorKind.Conflict);
    }

    public async Task<CustomerPaymentDetailDto> PostPaymentAsync(
        Guid paymentId,
        string? idempotencyKey,
        CancellationToken ct = default)
    {
        await using var tx = await _transactionCoordinator.BeginTransactionAsync(ct);

        var payment = await _db.CustomerPayments
            .Include(p => p.Allocations)
            .FirstOrDefaultAsync(p => p.Id == paymentId, ct)
            ?? throw new SalesDomainException("Customer payment not found.", SalesErrorKind.NotFound);

        if (payment.Status == CustomerPaymentStatus.Posted && !string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return (await GetPaymentByIdAsync(payment.Id, ct))!;
        }

        payment.EnsureCanPost();

        var companySettings = await _organizationQuery.GetCompanySettingsAsync(ct);
        var baseCurrency = string.IsNullOrWhiteSpace(companySettings?.BaseCurrencyCode)
            ? "USD"
            : companySettings.BaseCurrencyCode.Trim().ToUpperInvariant();
        if (!string.Equals(payment.CurrencyCode, baseCurrency, StringComparison.OrdinalIgnoreCase))
        {
            throw new SalesDomainException(
                $"Customer payment '{payment.PaymentNumber}' currency '{payment.CurrencyCode}' does not match company base currency '{baseCurrency}'.",
                SalesErrorKind.Conflict);
        }

        var receivableAccountCode = payment.ReceivableAccountCode;
        if (string.IsNullOrWhiteSpace(receivableAccountCode))
        {
            var controlAccount = await _accountingQuery.GetControlAccountAsync("AccountsReceivable", ct)
                ?? throw new SalesDomainException(
                    "No active AccountsReceivable control account is configured and no receivable account code was provided.");

            if (!controlAccount.IsActive || !controlAccount.IsPostable)
            {
                throw new SalesDomainException(
                    $"AccountsReceivable control account '{controlAccount.Code}' is not active and postable.",
                    SalesErrorKind.Conflict);
            }

            receivableAccountCode = controlAccount.Code;
        }

        if (payment.Allocations.Count > 0)
        {
            var invoiceIds = payment.Allocations.Select(a => a.SalesInvoiceId).Distinct().ToList();
            var invoices = await _db.SalesInvoices
                .Where(i => invoiceIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, ct);

            foreach (var allocation in payment.Allocations)
            {
                if (!invoices.TryGetValue(allocation.SalesInvoiceId, out var invoice))
                {
                    throw new SalesDomainException(
                        $"Allocated sales invoice '{allocation.InvoiceNumberSnapshot}' was not found.",
                        SalesErrorKind.NotFound);
                }

                if (invoice.CustomerId != payment.CustomerId)
                {
                    throw new SalesDomainException(
                        $"Sales invoice '{invoice.InvoiceNumber}' belongs to a different customer.",
                        SalesErrorKind.Conflict);
                }

                if (!string.Equals(invoice.CurrencyCode, payment.CurrencyCode, StringComparison.OrdinalIgnoreCase))
                {
                    throw new SalesDomainException(
                        $"Sales invoice '{invoice.InvoiceNumber}' currency '{invoice.CurrencyCode}' does not match payment currency '{payment.CurrencyCode}'.",
                        SalesErrorKind.Conflict);
                }

                invoice.ApplyPayment(allocation.AllocatedAmount);
            }
        }

        var journalKey = $"customer-payment-post:{payment.Id}";
        var journalLines = new List<PostJournalLineCommand>
        {
            new(
                payment.CashOrBankAccountCode,
                Debit: payment.Amount,
                Credit: 0m,
                Description: $"Customer Payment Receipt - {payment.PaymentNumber}"),
            new(
                receivableAccountCode,
                Debit: 0m,
                Credit: payment.Amount,
                Description: $"AR Settlement - {payment.PaymentNumber}")
        };

        var journal = await _accountingPosting.PostJournalAsync(
            journalKey,
            new PostJournalCommand(
                payment.PaymentDate,
                $"Customer Payment {payment.PaymentNumber}",
                "Sales",
                "CustomerPayment",
                payment.Id,
                payment.PaymentNumber,
                journalLines),
            ct);

        payment.MarkPosted(
            receivableAccountCode,
            journal.JournalEntryId,
            journal.JournalNumber,
            _timeProvider.GetUtcNow());

        await SaveWithConcurrencyGuardAsync(ct);
        await tx.CommitAsync(ct);

        return payment.ToDetailDto();
    }

    public async Task<CustomerPaymentDetailDto> ReversePaymentAsync(
        Guid paymentId,
        ReverseCustomerPaymentRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request?.Reason))
        {
            throw new SalesDomainException("Reversal reason is required.");
        }

        await using var tx = await _transactionCoordinator.BeginTransactionAsync(ct);

        var payment = await _db.CustomerPayments
            .Include(p => p.Allocations)
            .FirstOrDefaultAsync(p => p.Id == paymentId, ct)
            ?? throw new SalesDomainException("Customer payment not found.", SalesErrorKind.NotFound);

        payment.EnsureCanReverse();

        if (payment.Allocations.Count > 0)
        {
            var invoiceIds = payment.Allocations.Select(a => a.SalesInvoiceId).Distinct().ToList();
            var invoices = await _db.SalesInvoices
                .Where(i => invoiceIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, ct);

            foreach (var allocation in payment.Allocations)
            {
                if (!invoices.TryGetValue(allocation.SalesInvoiceId, out var invoice))
                {
                    throw new SalesDomainException(
                        $"Allocated sales invoice '{allocation.InvoiceNumberSnapshot}' was not found.",
                        SalesErrorKind.NotFound);
                }

                invoice.ReversePayment(allocation.AllocatedAmount);
            }
        }

        var reversalJournal = await _accountingPosting.ReverseJournalAsync(
            payment.PostedJournalId!.Value,
            new ReverseJournalCommand(request.Reason.Trim(), request.ReversalDate),
            ct);

        payment.MarkReversed(
            reversalJournal.JournalEntryId,
            request.Reason.Trim(),
            _timeProvider.GetUtcNow());

        await SaveWithConcurrencyGuardAsync(ct);
        await tx.CommitAsync(ct);

        return payment.ToDetailDto();
    }

    public async Task<CustomerPaymentDetailDto> CancelPaymentAsync(Guid paymentId, CancellationToken ct = default)
    {
        var payment = await _db.CustomerPayments
            .Include(p => p.Allocations)
            .FirstOrDefaultAsync(p => p.Id == paymentId, ct)
            ?? throw new SalesDomainException("Customer payment not found.", SalesErrorKind.NotFound);

        payment.Cancel();
        await SaveWithConcurrencyGuardAsync(ct);

        return payment.ToDetailDto();
    }

    private async Task ValidatePostableAccountAsync(string accountCode, string label, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(accountCode))
        {
            throw new SalesDomainException($"{label} code is required.");
        }

        var account = await _accountingQuery.GetAccountByCodeAsync(accountCode.Trim(), ct)
            ?? throw new SalesDomainException($"{label} '{accountCode.Trim()}' was not found.");

        if (!account.IsActive || !account.IsPostable)
        {
            throw new SalesDomainException(
                $"{label} '{account.Code}' is not active and postable.",
                SalesErrorKind.Conflict);
        }
    }

    private async Task<Dictionary<Guid, SalesInvoice>> LoadAndValidateAllocationInvoicesAsync(
        Guid customerId,
        string paymentCurrencyCode,
        IReadOnlyList<CustomerPaymentAllocationRequest> allocations,
        bool track,
        CancellationToken ct)
    {
        if (allocations.Select(a => a.SalesInvoiceId).Distinct().Count() != allocations.Count)
        {
            throw new SalesDomainException("Duplicate sales invoice IDs are not allowed in a single allocation request.");
        }

        var invoiceIds = allocations.Select(a => a.SalesInvoiceId).Where(id => id != Guid.Empty).Distinct().ToList();
        var query = track ? _db.SalesInvoices.AsQueryable() : _db.SalesInvoices.AsNoTracking();
        var invoices = await query
            .Where(i => invoiceIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, ct);

        foreach (var alloc in allocations)
        {
            if (alloc.SalesInvoiceId == Guid.Empty)
            {
                throw new SalesDomainException("Sales invoice ID is required on every allocation.");
            }

            if (alloc.AllocatedAmount <= 0m)
            {
                throw new SalesDomainException("Allocation amount must be greater than zero.");
            }

            if (!invoices.TryGetValue(alloc.SalesInvoiceId, out var invoice))
            {
                throw new SalesDomainException(
                    $"Sales invoice '{alloc.SalesInvoiceId}' was not found.",
                    SalesErrorKind.NotFound);
            }

            if (invoice.CustomerId != customerId)
            {
                throw new SalesDomainException(
                    $"Sales invoice '{invoice.InvoiceNumber}' belongs to a different customer.",
                    SalesErrorKind.Conflict);
            }

            if (!string.Equals(invoice.CurrencyCode, paymentCurrencyCode, StringComparison.OrdinalIgnoreCase))
            {
                throw new SalesDomainException(
                    $"Sales invoice '{invoice.InvoiceNumber}' currency '{invoice.CurrencyCode}' does not match payment currency '{paymentCurrencyCode}'.",
                    SalesErrorKind.Conflict);
            }

            if (invoice.Status is not (SalesInvoiceStatus.Posted or SalesInvoiceStatus.PartiallyPaid or SalesInvoiceStatus.Overdue))
            {
                throw new SalesDomainException(
                    $"Sales invoice '{invoice.InvoiceNumber}' must be Posted, PartiallyPaid, or Overdue to receive payment (current status: '{invoice.Status}').",
                    SalesErrorKind.Conflict);
            }

            var rounded = Math.Round(alloc.AllocatedAmount, 4, MidpointRounding.AwayFromZero);
            if (rounded > invoice.OutstandingAmount)
            {
                throw new SalesDomainException(
                    $"Allocation amount {rounded} exceeds outstanding amount {invoice.OutstandingAmount} on invoice '{invoice.InvoiceNumber}'.",
                    SalesErrorKind.Conflict);
            }
        }

        return invoices;
    }

    private static List<CustomerPaymentAllocationInput> BuildAllocationInputs(
        IReadOnlyList<CustomerPaymentAllocationRequest> allocations,
        IReadOnlyDictionary<Guid, SalesInvoice> invoices)
    {
        return allocations
            .Select(a => new CustomerPaymentAllocationInput(
                a.SalesInvoiceId,
                invoices[a.SalesInvoiceId].InvoiceNumber,
                a.AllocatedAmount))
            .ToList();
    }

    private void MarkNewAllocationsAdded(CustomerPayment payment, HashSet<Guid> existingAllocationIds)
    {
        foreach (var allocation in payment.Allocations)
        {
            if (!existingAllocationIds.Contains(allocation.Id))
            {
                _db.Entry(allocation).State = EntityState.Added;
            }
        }
    }

    private async Task SaveWithConcurrencyGuardAsync(CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new SalesDomainException(
                "Concurrent modification detected while updating payment or invoice balances. Please retry.",
                SalesErrorKind.Conflict);
        }
    }
}
