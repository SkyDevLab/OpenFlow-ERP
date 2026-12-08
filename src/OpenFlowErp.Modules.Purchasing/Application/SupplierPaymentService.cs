using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Modules.Accounting.Contracts;
using OpenFlowErp.Modules.Organization.Contracts;
using OpenFlowErp.Modules.Purchasing.Domain;
using OpenFlowErp.Modules.Purchasing.Persistence;

namespace OpenFlowErp.Modules.Purchasing.Application;

internal sealed class SupplierPaymentService
{
    private readonly PurchasingDbContext _dbContext;
    private readonly IModuleTransactionCoordinator _transactionCoordinator;
    private readonly IAccountingQueryService _accountingQueryService;
    private readonly IAccountingPostingService _accountingPostingService;
    private readonly IOrganizationQueryService _organizationQueryService;
    private readonly INumberSequenceService _numberSequenceService;
    private readonly TimeProvider _timeProvider;

    public SupplierPaymentService(
        PurchasingDbContext dbContext,
        IModuleTransactionCoordinator transactionCoordinator,
        IAccountingQueryService accountingQueryService,
        IAccountingPostingService accountingPostingService,
        IOrganizationQueryService organizationQueryService,
        INumberSequenceService numberSequenceService,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _transactionCoordinator = transactionCoordinator;
        _accountingQueryService = accountingQueryService;
        _accountingPostingService = accountingPostingService;
        _organizationQueryService = organizationQueryService;
        _numberSequenceService = numberSequenceService;
        _timeProvider = timeProvider;
    }

    public async Task<PagedResult<SupplierPaymentSummaryDto>> GetPaymentsAsync(
        Guid? supplierId,
        SupplierPaymentStatus? status,
        string? search,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = _dbContext.SupplierPayments.AsNoTracking().AsQueryable();

        if (supplierId.HasValue)
        {
            query = query.Where(p => p.SupplierId == supplierId.Value);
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
                p.SupplierNameSnapshot.ToLower().Contains(term) ||
                (p.ReferenceNumber != null && p.ReferenceNumber.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(p => p.PaymentDate)
            .ThenByDescending(p => p.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new SupplierPaymentSummaryDto(
                p.Id,
                p.PaymentNumber,
                p.SupplierId,
                p.SupplierNameSnapshot,
                p.PaymentDate,
                p.CurrencyCode,
                p.PaymentMethod,
                p.ReferenceNumber,
                p.Amount,
                p.AllocatedAmount,
                p.UnallocatedAmount,
                p.CashOrBankAccountCode,
                p.PayableAccountCode,
                p.Status,
                p.PostedJournalId,
                p.PostedJournalNumber,
                p.Allocations.Count,
                p.CreatedAtUtc,
                p.PostedAtUtc,
                p.ReversedAtUtc))
            .ToListAsync(ct);

        return new PagedResult<SupplierPaymentSummaryDto>(items, page, pageSize, totalCount);
    }

    public async Task<SupplierPaymentDto?> GetPaymentByIdAsync(Guid id, CancellationToken ct = default)
    {
        var payment = await _dbContext.SupplierPayments
            .AsNoTracking()
            .Include(p => p.Allocations)
            .FirstOrDefaultAsync(p => p.Id == id, ct);

        return payment is null ? null : Map(payment);
    }

    public async Task<SupplierPaymentDto> CreatePaymentAsync(
        CreateSupplierPaymentRequest request,
        string? idempotencyKey,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var normalizedKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
        if (normalizedKey is not null)
        {
            var existing = await _dbContext.SupplierPayments
                .AsNoTracking()
                .Include(p => p.Allocations)
                .FirstOrDefaultAsync(p => p.IdempotencyKey == normalizedKey, ct);

            if (existing is not null)
            {
                return Map(existing);
            }
        }

        var supplier = await _dbContext.Suppliers
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.SupplierId, ct)
            ?? throw new PurchasingDomainException(
                PurchasingErrorKind.NotFound,
                $"Supplier {request.SupplierId} was not found.");

        if (!supplier.IsActive)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Supplier '{supplier.Name}' is inactive.");
        }

        await ValidatePostableAccountAsync(request.CashOrBankAccountCode, "Cash or bank account", ct);

        if (!string.IsNullOrWhiteSpace(request.PayableAccountCode))
        {
            await ValidatePostableAccountAsync(request.PayableAccountCode, "Payable account", ct);
        }

        var currency = string.IsNullOrWhiteSpace(request.CurrencyCode)
            ? supplier.CurrencyCode
            : request.CurrencyCode.Trim().ToUpperInvariant();

        var allocationInputs = await ValidateAndBuildAllocationsAsync(
            supplier.Id,
            currency,
            request.Amount,
            request.Allocations,
            ct);

        var paymentNumber = await AllocatePaymentNumberAsync(request.PaymentDate, ct);

        var payment = SupplierPayment.Create(
            paymentNumber,
            supplier.Id,
            supplier.Name,
            request.PaymentDate,
            currency,
            request.PaymentMethod,
            request.ReferenceNumber,
            request.Notes,
            request.Amount,
            request.CashOrBankAccountCode,
            request.PayableAccountCode,
            normalizedKey);

        if (allocationInputs.Count > 0)
        {
            payment.SetAllocations(allocationInputs);
        }

        _dbContext.SupplierPayments.Add(payment);
        await _dbContext.SaveChangesAsync(ct);

        return Map(payment);
    }

    public async Task<SupplierPaymentDto> AllocateAsync(
        Guid paymentId,
        AllocateSupplierPaymentRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var payment = await _dbContext.SupplierPayments
            .Include(p => p.Allocations)
            .FirstOrDefaultAsync(p => p.Id == paymentId, ct)
            ?? throw new PurchasingDomainException(
                PurchasingErrorKind.NotFound,
                $"Supplier payment {paymentId} was not found.");

        if (payment.Status != SupplierPaymentStatus.Draft)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Cannot modify allocations on supplier payment {payment.PaymentNumber} in status {payment.Status}.");
        }

        var allocationInputs = await ValidateAndBuildAllocationsAsync(
            payment.SupplierId,
            payment.CurrencyCode,
            payment.Amount,
            request.Allocations,
            ct);

        payment.SetAllocations(allocationInputs);
        await _dbContext.SaveChangesAsync(ct);

        return Map(payment);
    }

    public async Task<SupplierPaymentDto> PostPaymentAsync(
        Guid paymentId,
        string? idempotencyKey,
        CancellationToken ct = default)
    {
        var payment = await _dbContext.SupplierPayments
            .Include(p => p.Allocations)
            .FirstOrDefaultAsync(p => p.Id == paymentId, ct)
            ?? throw new PurchasingDomainException(
                PurchasingErrorKind.NotFound,
                $"Supplier payment {paymentId} was not found.");

        if (payment.Status == SupplierPaymentStatus.Posted && !string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return Map(payment);
        }

        payment.EnsureCanPost();

        var companySettings = await _organizationQueryService.GetCompanySettingsAsync(ct);
        if (companySettings is not null &&
            !string.Equals(payment.CurrencyCode, companySettings.BaseCurrencyCode, StringComparison.OrdinalIgnoreCase))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Supplier payment {payment.PaymentNumber} currency '{payment.CurrencyCode}' does not match company base currency '{companySettings.BaseCurrencyCode}'.");
        }

        var payableAccountCode = await ResolvePayableAccountCodeAsync(payment.PayableAccountCode, ct);
        await ValidatePostableAccountAsync(payment.CashOrBankAccountCode, "Cash or bank account", ct);

        var period = await _organizationQueryService.GetFiscalPeriodForDateAsync(payment.PaymentDate, ct);
        if (period is not null && !string.Equals(period.Status, "Open", StringComparison.OrdinalIgnoreCase))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Fiscal period '{period.Name}' for payment date {payment.PaymentDate:yyyy-MM-dd} is {period.Status} and does not allow posting.");
        }

        var effectiveIdempotencyKey = $"supplier-payment-post:{payment.Id}";

        var now = _timeProvider.GetUtcNow();

        await using var transaction = await _transactionCoordinator.BeginTransactionAsync(ct);

        if (payment.Allocations.Count > 0)
        {
            var billIds = payment.Allocations.Select(a => a.PurchaseBillId).Distinct().ToList();
            var billsById = await _dbContext.PurchaseBills
                .Where(b => billIds.Contains(b.Id))
                .ToDictionaryAsync(b => b.Id, ct);

            foreach (var allocation in payment.Allocations)
            {
                if (!billsById.TryGetValue(allocation.PurchaseBillId, out var bill))
                {
                    throw new PurchasingDomainException(
                        PurchasingErrorKind.NotFound,
                        $"Allocated purchase bill {allocation.PurchaseBillId} was not found.");
                }

                if (bill.SupplierId != payment.SupplierId)
                {
                    throw new PurchasingDomainException(
                        PurchasingErrorKind.Validation,
                        $"Purchase bill {bill.BillNumber} does not belong to supplier '{payment.SupplierNameSnapshot}'.");
                }

                if (!string.Equals(bill.CurrencyCode, payment.CurrencyCode, StringComparison.OrdinalIgnoreCase))
                {
                    throw new PurchasingDomainException(
                        PurchasingErrorKind.Conflict,
                        $"Purchase bill {bill.BillNumber} currency '{bill.CurrencyCode}' does not match payment currency '{payment.CurrencyCode}'.");
                }

                bill.ApplyPayment(allocation.AllocatedAmount);
            }
        }

        var journalLines = new List<PostJournalLineCommand>
        {
            new(
                payableAccountCode,
                Debit: payment.Amount,
                Credit: 0m,
                Description: $"Accounts payable - {payment.SupplierNameSnapshot} ({payment.PaymentNumber})"),
            new(
                payment.CashOrBankAccountCode,
                Debit: 0m,
                Credit: payment.Amount,
                Description: $"Supplier payment {payment.PaymentNumber} ({payment.PaymentMethod})")
        };

        var journal = await _accountingPostingService.PostJournalAsync(
            effectiveIdempotencyKey,
            new PostJournalCommand(
                payment.PaymentDate,
                $"Supplier Payment {payment.PaymentNumber} - {payment.SupplierNameSnapshot}",
                "Purchasing",
                "SupplierPayment",
                payment.Id,
                payment.PaymentNumber,
                journalLines),
            ct);

        payment.MarkPosted(
            payableAccountCode,
            journal.JournalEntryId,
            journal.JournalNumber,
            now);

        try
        {
            await _dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                "The supplier payment or an allocated purchase bill was modified concurrently. Please retry.");
        }

        await transaction.CommitAsync(ct);

        return Map(payment);
    }

    public async Task<SupplierPaymentDto> ReversePaymentAsync(
        Guid paymentId,
        ReverseSupplierPaymentRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Reversal reason is required.");
        }

        var payment = await _dbContext.SupplierPayments
            .Include(p => p.Allocations)
            .FirstOrDefaultAsync(p => p.Id == paymentId, ct)
            ?? throw new PurchasingDomainException(
                PurchasingErrorKind.NotFound,
                $"Supplier payment {paymentId} was not found.");

        payment.EnsureCanReverse();

        var reason = request.Reason.Trim();
        var now = _timeProvider.GetUtcNow();

        await using var transaction = await _transactionCoordinator.BeginTransactionAsync(ct);

        if (payment.Allocations.Count > 0)
        {
            var billIds = payment.Allocations.Select(a => a.PurchaseBillId).Distinct().ToList();
            var billsById = await _dbContext.PurchaseBills
                .Where(b => billIds.Contains(b.Id))
                .ToDictionaryAsync(b => b.Id, ct);

            foreach (var allocation in payment.Allocations)
            {
                if (!billsById.TryGetValue(allocation.PurchaseBillId, out var bill))
                {
                    throw new PurchasingDomainException(
                        PurchasingErrorKind.NotFound,
                        $"Allocated purchase bill {allocation.PurchaseBillId} was not found.");
                }

                bill.ReversePayment(allocation.AllocatedAmount);
            }
        }

        var reversedJournal = await _accountingPostingService.ReverseJournalAsync(
            payment.PostedJournalId!.Value,
            new ReverseJournalCommand(reason, request.ReversalDate),
            ct);

        payment.MarkReversed(reversedJournal.JournalEntryId, reason, now);

        try
        {
            await _dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                "The supplier payment or an allocated purchase bill was modified concurrently. Please retry.");
        }

        await transaction.CommitAsync(ct);

        return Map(payment);
    }

    public async Task<SupplierPaymentDto> CancelPaymentAsync(Guid paymentId, CancellationToken ct = default)
    {
        var payment = await _dbContext.SupplierPayments
            .Include(p => p.Allocations)
            .FirstOrDefaultAsync(p => p.Id == paymentId, ct)
            ?? throw new PurchasingDomainException(
                PurchasingErrorKind.NotFound,
                $"Supplier payment {paymentId} was not found.");

        payment.Cancel();
        await _dbContext.SaveChangesAsync(ct);

        return Map(payment);
    }

    private async Task<List<SupplierPaymentAllocationInputData>> ValidateAndBuildAllocationsAsync(
        Guid supplierId,
        string currencyCode,
        decimal paymentAmount,
        IReadOnlyList<SupplierPaymentAllocationInput>? allocations,
        CancellationToken ct)
    {
        if (allocations is null || allocations.Count == 0)
        {
            return [];
        }

        var seenBills = new HashSet<Guid>();
        foreach (var item in allocations)
        {
            if (item.PurchaseBillId == Guid.Empty)
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.Validation,
                    "Purchase bill ID is required on allocation.");
            }

            if (!seenBills.Add(item.PurchaseBillId))
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.Validation,
                    $"Duplicate allocation for purchase bill {item.PurchaseBillId}.");
            }

            if (item.AllocatedAmount <= 0m)
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.Validation,
                    "Allocated amount must be greater than zero.");
            }
        }

        var totalAllocated = decimal.Round(
            allocations.Sum(a => decimal.Round(a.AllocatedAmount, 4, MidpointRounding.AwayFromZero)),
            4,
            MidpointRounding.AwayFromZero);

        if (totalAllocated > decimal.Round(paymentAmount, 4, MidpointRounding.AwayFromZero))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                $"Total allocated amount ({totalAllocated}) cannot exceed payment amount ({paymentAmount}).");
        }

        var billIds = allocations.Select(a => a.PurchaseBillId).ToList();
        var billsById = await _dbContext.PurchaseBills
            .AsNoTracking()
            .Where(b => billIds.Contains(b.Id))
            .ToDictionaryAsync(b => b.Id, ct);

        var result = new List<SupplierPaymentAllocationInputData>(allocations.Count);
        foreach (var item in allocations)
        {
            if (!billsById.TryGetValue(item.PurchaseBillId, out var bill))
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.NotFound,
                    $"Purchase bill {item.PurchaseBillId} was not found.");
            }

            if (bill.SupplierId != supplierId)
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.Validation,
                    $"Purchase bill {bill.BillNumber} belongs to a different supplier.");
            }

            if (!string.Equals(bill.CurrencyCode, currencyCode, StringComparison.OrdinalIgnoreCase))
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.Conflict,
                    $"Purchase bill {bill.BillNumber} currency '{bill.CurrencyCode}' does not match payment currency '{currencyCode}'.");
            }

            if (bill.Status is not (PurchaseBillStatus.Posted or PurchaseBillStatus.PartiallyPaid or PurchaseBillStatus.Overdue))
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.Conflict,
                    $"Purchase bill {bill.BillNumber} in status {bill.Status} cannot receive payment allocations.");
            }

            var roundedAmount = decimal.Round(item.AllocatedAmount, 4, MidpointRounding.AwayFromZero);
            if (roundedAmount > bill.OutstandingAmount)
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.Conflict,
                    $"Allocated amount ({roundedAmount}) exceeds outstanding amount ({bill.OutstandingAmount}) on purchase bill {bill.BillNumber}.");
            }

            result.Add(new SupplierPaymentAllocationInputData(
                bill.Id,
                bill.BillNumber,
                roundedAmount));
        }

        return result;
    }

    private async Task ValidatePostableAccountAsync(string accountCode, string fieldName, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(accountCode))
        {
            throw new PurchasingDomainException(PurchasingErrorKind.Validation, $"{fieldName} code is required.");
        }

        var normalized = accountCode.Trim().ToUpperInvariant();
        var account = await _accountingQueryService.GetAccountByCodeAsync(normalized, ct)
            ?? throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                $"{fieldName} '{normalized}' was not found in Accounting.");

        if (!account.IsActive || !account.IsPostable)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"{fieldName} '{normalized}' is not active and postable.");
        }
    }

    private async Task<string> ResolvePayableAccountCodeAsync(string? configuredPayableAccountCode, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(configuredPayableAccountCode))
        {
            var normalized = configuredPayableAccountCode.Trim().ToUpperInvariant();
            await ValidatePostableAccountAsync(normalized, "Payable account", ct);
            return normalized;
        }

        var apControl = await _accountingQueryService.GetControlAccountAsync("AccountsPayable", ct);
        if (apControl is null || !apControl.IsActive || !apControl.IsPostable)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                "No active postable AccountsPayable control account is configured in Accounting.");
        }

        return apControl.Code;
    }

    private async Task<string> AllocatePaymentNumberAsync(DateOnly paymentDate, CancellationToken ct)
    {
        try
        {
            var allocated = await _numberSequenceService.AllocateNextAsync("SPAY", paymentDate, ct);
            return allocated.FormattedNumber;
        }
        catch
        {
            return $"SPAY-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
        }
    }

    internal static SupplierPaymentDto Map(SupplierPayment p) =>
        new(
            p.Id,
            p.PaymentNumber,
            p.SupplierId,
            p.SupplierNameSnapshot,
            p.PaymentDate,
            p.CurrencyCode,
            p.PaymentMethod,
            p.ReferenceNumber,
            p.Notes,
            p.Amount,
            p.AllocatedAmount,
            p.UnallocatedAmount,
            p.CashOrBankAccountCode,
            p.PayableAccountCode,
            p.Status,
            p.PostedJournalId,
            p.PostedJournalNumber,
            p.CreatedAtUtc,
            p.UpdatedAtUtc,
            p.PostedAtUtc,
            p.ReversedJournalId,
            p.ReversedAtUtc,
            p.ReversalReason,
            p.Allocations
                .OrderBy(a => a.BillNumberSnapshot)
                .Select(a => new SupplierPaymentAllocationDto(
                    a.Id,
                    a.PurchaseBillId,
                    a.BillNumberSnapshot,
                    a.AllocatedAmount))
                .ToList());
}
