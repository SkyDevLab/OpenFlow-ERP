using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Modules.Accounting.Domain;
using OpenFlowErp.Modules.Accounting.Persistence;
using OpenFlowErp.Modules.Organization.Contracts;

namespace OpenFlowErp.Modules.Accounting.Application;

internal sealed class FinancialReportingService
{
    private readonly AccountingDbContext _db;
    private readonly IOrganizationQueryService _organization;

    public FinancialReportingService(AccountingDbContext db, IOrganizationQueryService organization)
    {
        _db = db;
        _organization = organization;
    }

    public async Task<GeneralLedgerReportDto> GetGeneralLedgerAsync(
        Guid? accountId,
        DateOnly? fromDate,
        DateOnly? toDate,
        Guid? fiscalPeriodId,
        int page = 1,
        int pageSize = 50,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        if (fromDate.HasValue && toDate.HasValue && fromDate.Value > toDate.Value)
        {
            throw new AccountingDomainException("From date cannot be after to date.");
        }

        var effectiveFromDate = fromDate;
        var effectiveToDate = toDate;
        if (fiscalPeriodId.HasValue && !effectiveFromDate.HasValue)
        {
            var period = await _organization.GetFiscalPeriodByIdAsync(fiscalPeriodId.Value, ct);
            if (period is not null)
            {
                effectiveFromDate = period.StartDate;
                effectiveToDate ??= period.EndDate;
            }
        }

        string? accountCode = null;
        string? accountName = null;
        string? normalBalance = null;

        if (accountId.HasValue)
        {
            var account = await _db.Accounts.AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == accountId.Value, ct)
                ?? throw new AccountingDomainException("Account was not found.", AccountingErrorKind.NotFound);

            accountCode = account.Code;
            accountName = account.Name;
            normalBalance = account.NormalBalance.ToString();
        }

        var currencyCode = await GetCurrencyCodeAsync(ct);

        decimal openingBalance = 0m;
        if (accountId.HasValue && effectiveFromDate.HasValue)
        {
            // Load scalar rows and sum in memory for SQLite compatibility.
            var openingRows = await (
                from line in _db.JournalEntryLines.AsNoTracking()
                join entry in _db.JournalEntries.AsNoTracking() on line.JournalEntryId equals entry.Id
                where (entry.Status == JournalStatus.Posted || entry.Status == JournalStatus.Reversed)
                      && line.AccountId == accountId.Value
                      && entry.EntryDate < effectiveFromDate.Value
                select new { line.Debit, line.Credit })
                .ToListAsync(ct);

            var preDebit = openingRows.Sum(x => x.Debit);
            var preCredit = openingRows.Sum(x => x.Credit);
            openingBalance = normalBalance == nameof(NormalBalance.Debit)
                ? preDebit - preCredit
                : preCredit - preDebit;
        }

        var baseQuery =
            from line in _db.JournalEntryLines.AsNoTracking()
            join entry in _db.JournalEntries.AsNoTracking() on line.JournalEntryId equals entry.Id
            join acc in _db.Accounts.AsNoTracking() on line.AccountId equals acc.Id
            where entry.Status == JournalStatus.Posted || entry.Status == JournalStatus.Reversed
            select new { line, entry, acc };

        if (accountId.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.line.AccountId == accountId.Value);
        }

        if (effectiveFromDate.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.entry.EntryDate >= effectiveFromDate.Value);
        }

        if (effectiveToDate.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.entry.EntryDate <= effectiveToDate.Value);
        }

        if (fiscalPeriodId.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.entry.FiscalPeriodId == fiscalPeriodId.Value);
        }

        var orderedQuery = baseQuery
            .OrderBy(x => x.entry.EntryDate)
            .ThenBy(x => x.entry.PostedAtUtc)
            .ThenBy(x => x.entry.JournalNumber)
            .ThenBy(x => x.line.LineNumber);

        var allAmounts = await orderedQuery
            .Select(x => new { x.line.Debit, x.line.Credit })
            .ToListAsync(ct);

        var totalCount = allAmounts.Count;
        var totalDebit = allAmounts.Sum(x => x.Debit);
        var totalCredit = allAmounts.Sum(x => x.Credit);

        var isCreditNormal = normalBalance == nameof(NormalBalance.Credit);
        var closingBalance = openingBalance + (isCreditNormal ? totalCredit - totalDebit : totalDebit - totalCredit);

        var skip = (page - 1) * pageSize;
        var running = openingBalance;
        for (var i = 0; i < Math.Min(skip, totalCount); i++)
        {
            running += isCreditNormal
                ? allAmounts[i].Credit - allAmounts[i].Debit
                : allAmounts[i].Debit - allAmounts[i].Credit;
        }

        var pageRows = await orderedQuery
            .Skip(skip)
            .Take(pageSize)
            .Select(x => new
            {
                JournalEntryId = x.entry.Id,
                x.entry.JournalNumber,
                x.entry.EntryDate,
                x.entry.FiscalPeriodId,
                x.line.AccountId,
                AccountCode = x.acc.Code,
                AccountName = x.acc.Name,
                x.entry.SourceModule,
                x.entry.SourceDocumentType,
                x.entry.SourceDocumentId,
                x.entry.ReferenceNumber,
                x.entry.Description,
                LineDescription = x.line.Description,
                x.line.Debit,
                x.line.Credit,
                x.entry.PostedAtUtc
            })
            .ToListAsync(ct);

        var lines = new List<GeneralLedgerLineDto>(pageRows.Count);
        foreach (var row in pageRows)
        {
            running += isCreditNormal
                ? row.Credit - row.Debit
                : row.Debit - row.Credit;

            lines.Add(new GeneralLedgerLineDto(
                row.JournalEntryId,
                row.JournalNumber,
                row.EntryDate,
                row.FiscalPeriodId,
                row.AccountId,
                row.AccountCode,
                row.AccountName,
                row.SourceModule,
                row.SourceDocumentType,
                row.SourceDocumentId,
                row.ReferenceNumber,
                row.Description,
                row.LineDescription,
                row.Debit,
                row.Credit,
                running,
                row.PostedAtUtc));
        }

        return new GeneralLedgerReportDto(
            accountId,
            accountCode,
            accountName,
            normalBalance,
            effectiveFromDate,
            effectiveToDate,
            fiscalPeriodId,
            currencyCode,
            openingBalance,
            totalDebit,
            totalCredit,
            closingBalance,
            new PagedResult<GeneralLedgerLineDto>(lines, page, pageSize, totalCount));
    }

    public async Task<TrialBalanceReportDto> GetTrialBalanceAsync(
        DateOnly? fromDate,
        DateOnly? toDate,
        Guid? fiscalPeriodId,
        bool includeZeroBalances = false,
        CancellationToken ct = default)
    {
        if (fromDate.HasValue && toDate.HasValue && fromDate.Value > toDate.Value)
        {
            throw new AccountingDomainException("From date cannot be after to date.");
        }

        var effectiveFromDate = fromDate;
        var effectiveToDate = toDate;
        if (fiscalPeriodId.HasValue && !effectiveFromDate.HasValue)
        {
            var period = await _organization.GetFiscalPeriodByIdAsync(fiscalPeriodId.Value, ct);
            if (period is not null)
            {
                effectiveFromDate = period.StartDate;
                effectiveToDate ??= period.EndDate;
            }
        }

        var currencyCode = await GetCurrencyCodeAsync(ct);
        var accounts = await _db.Accounts.AsNoTracking()
            .OrderBy(a => a.Code)
            .ToListAsync(ct);

        var lineQuery =
            from line in _db.JournalEntryLines.AsNoTracking()
            join entry in _db.JournalEntries.AsNoTracking() on line.JournalEntryId equals entry.Id
            where entry.Status == JournalStatus.Posted || entry.Status == JournalStatus.Reversed
            select new
            {
                line.AccountId,
                entry.EntryDate,
                entry.FiscalPeriodId,
                line.Debit,
                line.Credit
            };

        if (effectiveToDate.HasValue)
        {
            lineQuery = lineQuery.Where(x => x.EntryDate <= effectiveToDate.Value);
        }

        if (!effectiveFromDate.HasValue && fiscalPeriodId.HasValue)
        {
            lineQuery = lineQuery.Where(x => x.FiscalPeriodId == fiscalPeriodId.Value);
        }

        // Load scalar rows and aggregate in memory for SQLite compatibility.
        var postedLines = await lineQuery.ToListAsync(ct);

        var openingByAccount = new Dictionary<Guid, (decimal Debit, decimal Credit)>();
        var periodByAccount = new Dictionary<Guid, (decimal Debit, decimal Credit)>();

        foreach (var row in postedLines)
        {
            if (effectiveFromDate.HasValue && row.EntryDate < effectiveFromDate.Value)
            {
                openingByAccount.TryGetValue(row.AccountId, out var current);
                openingByAccount[row.AccountId] = (current.Debit + row.Debit, current.Credit + row.Credit);
                continue;
            }

            if (fiscalPeriodId.HasValue && row.FiscalPeriodId != fiscalPeriodId.Value)
            {
                continue;
            }

            periodByAccount.TryGetValue(row.AccountId, out var periodCurrent);
            periodByAccount[row.AccountId] = (periodCurrent.Debit + row.Debit, periodCurrent.Credit + row.Credit);
        }

        var rows = new List<TrialBalanceRowDto>();
        decimal totalOpeningDebit = 0m;
        decimal totalOpeningCredit = 0m;
        decimal totalPeriodDebit = 0m;
        decimal totalPeriodCredit = 0m;
        decimal totalClosingDebit = 0m;
        decimal totalClosingCredit = 0m;

        foreach (var account in accounts)
        {
            openingByAccount.TryGetValue(account.Id, out var opening);
            periodByAccount.TryGetValue(account.Id, out var period);

            var openingNet = opening.Debit - opening.Credit;
            var openingDebit = openingNet > 0m ? openingNet : 0m;
            var openingCredit = openingNet < 0m ? -openingNet : 0m;

            var closingNet = (opening.Debit + period.Debit) - (opening.Credit + period.Credit);
            var closingDebit = closingNet > 0m ? closingNet : 0m;
            var closingCredit = closingNet < 0m ? -closingNet : 0m;

            var isZero = openingDebit == 0m
                         && openingCredit == 0m
                         && period.Debit == 0m
                         && period.Credit == 0m
                         && closingDebit == 0m
                         && closingCredit == 0m;

            if (!includeZeroBalances && isZero)
            {
                continue;
            }

            rows.Add(new TrialBalanceRowDto(
                account.Id,
                account.Code,
                account.Name,
                account.Type.ToString(),
                account.NormalBalance.ToString(),
                openingDebit,
                openingCredit,
                period.Debit,
                period.Credit,
                closingDebit,
                closingCredit));

            totalOpeningDebit += openingDebit;
            totalOpeningCredit += openingCredit;
            totalPeriodDebit += period.Debit;
            totalPeriodCredit += period.Credit;
            totalClosingDebit += closingDebit;
            totalClosingCredit += closingCredit;
        }

        return new TrialBalanceReportDto(
            effectiveFromDate,
            effectiveToDate,
            fiscalPeriodId,
            currencyCode,
            rows,
            totalOpeningDebit,
            totalOpeningCredit,
            totalPeriodDebit,
            totalPeriodCredit,
            totalClosingDebit,
            totalClosingCredit,
            totalClosingDebit == totalClosingCredit);
    }

    private async Task<string?> GetCurrencyCodeAsync(CancellationToken ct)
    {
        var settings = await _organization.GetCompanySettingsAsync(ct);
        return settings?.BaseCurrencyCode;
    }
}
