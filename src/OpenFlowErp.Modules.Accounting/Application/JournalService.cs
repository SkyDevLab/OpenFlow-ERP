using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Modules.Accounting.Contracts;
using OpenFlowErp.Modules.Accounting.Domain;
using OpenFlowErp.Modules.Accounting.Persistence;
using OpenFlowErp.Modules.Organization.Contracts;

namespace OpenFlowErp.Modules.Accounting.Application;

internal sealed class JournalService : IAccountingPostingService
{
    public const string JournalDocumentType = "JE";

    private readonly AccountingDbContext _db;
    private readonly IOrganizationQueryService _organization;
    private readonly INumberSequenceService _numberSequences;
    private readonly IModuleTransactionCoordinator _transactions;

    public JournalService(
        AccountingDbContext db,
        IOrganizationQueryService organization,
        INumberSequenceService numberSequences,
        IModuleTransactionCoordinator transactions)
    {
        _db = db;
        _organization = organization;
        _numberSequences = numberSequences;
        _transactions = transactions;
    }

    public async Task<PagedResult<JournalEntryDto>> GetJournalsAsync(
        string? search,
        string? status,
        DateOnly? fromDate,
        DateOnly? toDate,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var query = _db.JournalEntries.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(j =>
                j.JournalNumber.ToLower().Contains(term) ||
                j.Description.ToLower().Contains(term) ||
                (j.ReferenceNumber != null && j.ReferenceNumber.ToLower().Contains(term)));
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<JournalStatus>(status.Trim(), true, out var parsed) || int.TryParse(status, out _))
            {
                throw new AccountingDomainException($"'{status}' is not a valid journal status.");
            }

            query = query.Where(j => j.Status == parsed);
        }

        if (fromDate.HasValue)
        {
            query = query.Where(j => j.EntryDate >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            query = query.Where(j => j.EntryDate <= toDate.Value);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(j => j.EntryDate)
            .ThenByDescending(j => j.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<JournalEntryDto>(items.Select(ToDto).ToList(), page, pageSize, total);
    }

    public async Task<JournalEntryDetailDto?> GetJournalByIdAsync(Guid id, CancellationToken ct)
    {
        var journal = await _db.JournalEntries.AsNoTracking()
            .Include(j => j.Lines)
            .FirstOrDefaultAsync(j => j.Id == id, ct);
        return journal is null ? null : await ToDetailAsync(journal, ct);
    }

    public async Task<JournalEntryDetailDto> CreateJournalAsync(SaveJournalRequest request, CancellationToken ct)
    {
        var inputs = ToInputs(request);
        await ValidateAccountsAsync(inputs, requireActive: true, allowControlAccounts: false, ct);
        var currency = await BaseCurrencyAsync(ct);
        var number = await AllocateNumberAsync(request.EntryDate, ct);

        var journal = JournalEntry.CreateDraft(
            number, request.EntryDate, currency, request.Description, request.ReferenceNumber,
            "manual", null, null, null, inputs);

        _db.JournalEntries.Add(journal);
        await SaveAsync(ct);
        return await ToDetailAsync(journal, ct);
    }

    public async Task<JournalEntryDetailDto> UpdateJournalAsync(Guid id, SaveJournalRequest request, CancellationToken ct)
    {
        var journal = await LoadAsync(id, ct);
        var inputs = ToInputs(request);
        await ValidateAccountsAsync(inputs, requireActive: true, allowControlAccounts: false, ct);

        // Replace lines explicitly so new rows are inserted and old rows deleted.
        var oldLines = journal.Lines.ToList();
        journal.UpdateDraft(request.EntryDate, request.Description, request.ReferenceNumber, inputs);
        _db.JournalEntryLines.RemoveRange(oldLines);
        _db.JournalEntryLines.AddRange(journal.Lines);

        await SaveAsync(ct);
        return await ToDetailAsync(journal, ct);
    }

    public async Task DeleteJournalAsync(Guid id, CancellationToken ct)
    {
        var journal = await LoadAsync(id, ct);
        journal.EnsureDeletable();
        _db.JournalEntries.Remove(journal);
        await SaveAsync(ct);
    }

    public async Task<JournalEntryDetailDto> SubmitAsync(Guid id, CancellationToken ct)
    {
        var journal = await LoadAsync(id, ct);
        await ValidateAccountsAsync(ToInputs(journal), requireActive: true, allowControlAccounts: false, ct);
        journal.Submit();
        await SaveAsync(ct);
        return await ToDetailAsync(journal, ct);
    }

    public async Task<JournalEntryDetailDto> RevertToDraftAsync(Guid id, CancellationToken ct)
    {
        var journal = await LoadAsync(id, ct);
        journal.RevertToDraft();
        await SaveAsync(ct);
        return await ToDetailAsync(journal, ct);
    }

    public Task<JournalEntryDetailDto> PostAsync(Guid id, CancellationToken ct) =>
        _transactions.ExecuteInTransactionAsync(async token =>
        {
            var journal = await LoadAsync(id, token);
            await ValidateAccountsAsync(ToInputs(journal), requireActive: true, allowControlAccounts: false, token);
            var period = await RequireOpenPeriodAsync(journal.EntryDate, token);
            await EnsureBaseCurrencyAsync(journal.CurrencyCode, token);
            journal.Post(period.Id, DateTimeOffset.UtcNow);
            await SaveAsync(token);
            return await ToDetailAsync(journal, token);
        }, ct);

    public Task<JournalEntryDetailDto> ReverseAsync(Guid id, ReverseJournalRequest request, CancellationToken ct) =>
        _transactions.ExecuteInTransactionAsync(async token =>
        {
            var original = await LoadAsync(id, token);
            if (original.ReversesJournalId.HasValue)
            {
                throw new AccountingDomainException(
                    "Reversal journals cannot be reversed.", AccountingErrorKind.Conflict);
            }

            if (!string.Equals(original.SourceModule, "manual", StringComparison.OrdinalIgnoreCase))
            {
                throw new AccountingDomainException(
                    $"Journals originated from '{original.SourceModule}' must be reversed through their source document.",
                    AccountingErrorKind.Conflict);
            }

            if (original.Status != JournalStatus.Posted)
            {
                throw new AccountingDomainException(
                    "Only posted journals can be reversed.", AccountingErrorKind.Conflict);
            }

            var reversalDate = request.ReversalDate ?? original.EntryDate;
            var period = await RequireOpenPeriodAsync(reversalDate, token);
            var number = await AllocateNumberAsync(reversalDate, token);

            var lines = original.Lines
                .OrderBy(l => l.LineNumber)
                .Select(l => new JournalLineInput(l.AccountId, l.Description, l.Credit, l.Debit))
                .ToList();

            var reversal = JournalEntry.CreateDraft(
                number, reversalDate, original.CurrencyCode,
                $"Reversal of {original.JournalNumber}: {original.Description}".Truncate(500),
                original.ReferenceNumber, original.SourceModule, original.SourceDocumentType,
                original.SourceDocumentId, null, lines);
            reversal.LinkAsReversalOf(original.Id, request.Reason);
            reversal.Post(period.Id, DateTimeOffset.UtcNow);
            original.MarkReversed(reversal.Id);

            _db.JournalEntries.Add(reversal);
            await SaveAsync(token);
            return await ToDetailAsync(reversal, token);
        }, ct);

    public async Task<PostedJournalDto> PostJournalAsync(
        string idempotencyKey,
        PostJournalCommand command,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            throw new AccountingDomainException("An idempotency key is required to post a journal.");
        }

        if (string.IsNullOrWhiteSpace(command.SourceModule))
        {
            throw new AccountingDomainException("The source module is required.");
        }

        if (command.Lines is null)
        {
            throw new AccountingDomainException("Journal entry must have at least two lines.");
        }

        var key = idempotencyKey.Trim();
        return await _transactions.ExecuteInTransactionAsync(async token =>
        {
            var existing = await _db.JournalEntries.AsNoTracking()
                .FirstOrDefaultAsync(j => j.IdempotencyKey == key, token);
            if (existing is not null)
            {
                return ToPosted(existing, isReplay: true);
            }

            var codes = command.Lines.Select(l => Account.NormalizeCode(l.AccountCode)).Distinct().ToList();
            var accounts = await _db.Accounts.AsNoTracking()
                .Where(a => codes.Contains(a.Code))
                .ToDictionaryAsync(a => a.Code, token);
            var missing = codes.Where(c => !accounts.ContainsKey(c)).ToList();
            if (missing.Count > 0)
            {
                throw new AccountingDomainException($"Unknown account code(s): {string.Join(", ", missing)}.");
            }

            var inputs = command.Lines
                .Select(l => new JournalLineInput(
                    accounts[Account.NormalizeCode(l.AccountCode)].Id, l.Description, l.Debit, l.Credit))
                .ToList();

            await ValidateAccountsAsync(inputs, requireActive: true, allowControlAccounts: true, token);
            var period = await RequireOpenPeriodAsync(command.EntryDate, token);
            var currency = await BaseCurrencyAsync(token);
            var number = await AllocateNumberAsync(command.EntryDate, token);

            var journal = JournalEntry.CreateDraft(
                number, command.EntryDate, currency, command.Description, command.ReferenceNumber,
                command.SourceModule, command.SourceDocumentType, command.SourceDocumentId, key, inputs);
            journal.Post(period.Id, DateTimeOffset.UtcNow);

            _db.JournalEntries.Add(journal);
            await SaveAsync(token);
            return ToPosted(journal, isReplay: false);
        }, ct);
    }

    public async Task<PostedJournalDto> ReverseJournalAsync(
        Guid journalEntryId,
        ReverseJournalCommand command,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return await _transactions.ExecuteInTransactionAsync(async token =>
        {
            var original = await LoadAsync(journalEntryId, token);
            if (original.ReversesJournalId.HasValue)
            {
                throw new AccountingDomainException(
                    "Reversal journals cannot be reversed.",
                    AccountingErrorKind.Conflict);
            }

            if (original.Status == JournalStatus.Reversed && original.ReversedByJournalId.HasValue)
            {
                var existingReversal = await _db.JournalEntries.AsNoTracking()
                    .FirstAsync(j => j.Id == original.ReversedByJournalId.Value, token);
                return ToPosted(existingReversal, isReplay: true);
            }

            if (original.Status != JournalStatus.Posted)
            {
                throw new AccountingDomainException(
                    "Only posted journals can be reversed.",
                    AccountingErrorKind.Conflict);
            }

            var reversalDate = command.ReversalDate ?? original.EntryDate;
            var period = await RequireOpenPeriodAsync(reversalDate, token);
            var number = await AllocateNumberAsync(reversalDate, token);

            var lines = original.Lines
                .OrderBy(l => l.LineNumber)
                .Select(l => new JournalLineInput(l.AccountId, l.Description, l.Credit, l.Debit))
                .ToList();

            var reversal = JournalEntry.CreateDraft(
                number, reversalDate, original.CurrencyCode,
                $"Reversal of {original.JournalNumber}: {original.Description}".Truncate(500),
                original.ReferenceNumber, original.SourceModule, original.SourceDocumentType,
                original.SourceDocumentId, null, lines);
            reversal.LinkAsReversalOf(original.Id, command.Reason);
            reversal.Post(period.Id, DateTimeOffset.UtcNow);
            original.MarkReversed(reversal.Id);

            _db.JournalEntries.Add(reversal);
            await SaveAsync(token);
            return ToPosted(reversal, isReplay: false);
        }, ct);
    }

    private async Task<JournalEntry> LoadAsync(Guid id, CancellationToken ct) =>
        await _db.JournalEntries.Include(j => j.Lines).FirstOrDefaultAsync(j => j.Id == id, ct)
        ?? throw new AccountingDomainException("Journal entry was not found.", AccountingErrorKind.NotFound);

    private async Task ValidateAccountsAsync(
        IReadOnlyCollection<JournalLineInput> lines,
        bool requireActive,
        bool allowControlAccounts,
        CancellationToken ct)
    {
        var ids = lines.Select(l => l.AccountId).Distinct().ToList();
        var accounts = await _db.Accounts.AsNoTracking().Where(a => ids.Contains(a.Id)).ToListAsync(ct);
        var parentIds = await _db.Accounts.AsNoTracking()
            .Where(a => a.ParentAccountId != null && ids.Contains(a.ParentAccountId.Value))
            .Select(a => a.ParentAccountId!.Value)
            .Distinct()
            .ToListAsync(ct);

        foreach (var id in ids)
        {
            var account = accounts.FirstOrDefault(a => a.Id == id)
                ?? throw new AccountingDomainException($"Account {id} was not found.");

            if (requireActive && !account.IsActive)
            {
                throw new AccountingDomainException($"Account {account.Code} is inactive.");
            }

            if (parentIds.Contains(id))
            {
                throw new AccountingDomainException(
                    $"Account {account.Code} is a group account and cannot be posted to directly.");
            }

            if (account.IsControlAccount && !allowControlAccounts)
            {
                throw new AccountingDomainException(
                    $"Account {account.Code} is a control account and can only be posted by its subledger.");
            }
        }
    }

    private async Task<FiscalPeriodDto> RequireOpenPeriodAsync(DateOnly date, CancellationToken ct)
    {
        var period = await _organization.GetFiscalPeriodForDateAsync(date, ct)
            ?? throw new AccountingDomainException($"No fiscal period exists for {date:yyyy-MM-dd}.");

        if (!string.Equals(period.Status, "Open", StringComparison.OrdinalIgnoreCase))
        {
            throw new AccountingDomainException(
                $"Fiscal period '{period.Name}' is {period.Status.ToLowerInvariant()}; posting is not allowed.",
                AccountingErrorKind.Conflict);
        }

        return period;
    }

    private async Task<string> BaseCurrencyAsync(CancellationToken ct)
    {
        var settings = await _organization.GetCompanySettingsAsync(ct);
        if (settings is null || string.IsNullOrWhiteSpace(settings.BaseCurrencyCode))
        {
            throw new AccountingDomainException(
                "Company base currency is not configured. Configure company settings first.");
        }

        return settings.BaseCurrencyCode.Trim().ToUpperInvariant();
    }

    private async Task EnsureBaseCurrencyAsync(string currencyCode, CancellationToken ct)
    {
        var baseCurrency = await BaseCurrencyAsync(ct);
        if (!string.Equals(baseCurrency, currencyCode, StringComparison.OrdinalIgnoreCase))
        {
            throw new AccountingDomainException(
                $"Journal currency {currencyCode} differs from the company base currency {baseCurrency}.");
        }
    }

    private async Task<string> AllocateNumberAsync(DateOnly date, CancellationToken ct)
    {
        try
        {
            var allocated = await _numberSequences.AllocateNextAsync(JournalDocumentType, date, ct);
            if (!string.IsNullOrWhiteSpace(allocated.FormattedNumber))
            {
                return allocated.FormattedNumber;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Fallback when the JE number sequence is not configured yet.
        }

        return $"{JournalDocumentType}-{date:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new AccountingDomainException(
                "The journal was modified by another user. Reload and retry.", AccountingErrorKind.Conflict);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        {
            throw new AccountingDomainException(
                "A conflicting journal already exists (duplicate number, key or reversal).",
                AccountingErrorKind.Conflict);
        }
    }

    private static List<JournalLineInput> ToInputs(SaveJournalRequest request) =>
        (request.Lines ?? []).Select(l => new JournalLineInput(l.AccountId, l.Description, l.Debit, l.Credit)).ToList();

    private static List<JournalLineInput> ToInputs(JournalEntry journal) =>
        journal.Lines.Select(l => new JournalLineInput(l.AccountId, l.Description, l.Debit, l.Credit)).ToList();

    private async Task<JournalEntryDetailDto> ToDetailAsync(JournalEntry j, CancellationToken ct)
    {
        var ids = j.Lines.Select(l => l.AccountId).Distinct().ToList();
        var accounts = await _db.Accounts.AsNoTracking()
            .Where(a => ids.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, ct);

        var lines = j.Lines.OrderBy(l => l.LineNumber).Select(l =>
        {
            accounts.TryGetValue(l.AccountId, out var account);
            return new JournalEntryLineDto(
                l.Id, l.LineNumber, l.AccountId, account?.Code ?? string.Empty, account?.Name ?? string.Empty,
                l.Description, l.Debit, l.Credit);
        }).ToList();

        return new JournalEntryDetailDto(
            j.Id, j.JournalNumber, j.EntryDate, j.FiscalPeriodId, j.CurrencyCode, j.Description,
            j.ReferenceNumber, j.Status.ToString(), j.SourceModule, j.TotalDebit, j.TotalCredit,
            j.ReversesJournalId, j.ReversedByJournalId, j.PostedAtUtc, j.CreatedAtUtc, j.ReversalReason, lines);
    }

    private static JournalEntryDto ToDto(JournalEntry j) => new(
        j.Id, j.JournalNumber, j.EntryDate, j.FiscalPeriodId, j.CurrencyCode, j.Description,
        j.ReferenceNumber, j.Status.ToString(), j.SourceModule, j.TotalDebit, j.TotalCredit,
        j.ReversesJournalId, j.ReversedByJournalId, j.PostedAtUtc, j.CreatedAtUtc);

    private static PostedJournalDto ToPosted(JournalEntry j, bool isReplay) => new(
        j.Id, j.JournalNumber, j.EntryDate, j.FiscalPeriodId ?? Guid.Empty, j.TotalDebit, j.TotalCredit, isReplay);
}

internal static class StringExtensions
{
    public static string Truncate(this string value, int max) => value.Length <= max ? value : value[..max];
}
