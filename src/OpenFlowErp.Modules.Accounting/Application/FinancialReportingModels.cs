namespace OpenFlowErp.Modules.Accounting.Application;

public sealed record GeneralLedgerLineDto(
    Guid JournalEntryId,
    string JournalNumber,
    DateOnly EntryDate,
    Guid? FiscalPeriodId,
    Guid AccountId,
    string AccountCode,
    string AccountName,
    string SourceModule,
    string? SourceDocumentType,
    Guid? SourceDocumentId,
    string? ReferenceNumber,
    string Description,
    string? LineDescription,
    decimal Debit,
    decimal Credit,
    decimal RunningBalance,
    DateTimeOffset? PostedAtUtc);

public sealed record GeneralLedgerReportDto(
    Guid? AccountId,
    string? AccountCode,
    string? AccountName,
    string? NormalBalance,
    DateOnly? FromDate,
    DateOnly? ToDate,
    Guid? FiscalPeriodId,
    string? CurrencyCode,
    decimal OpeningBalance,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal ClosingBalance,
    PagedResult<GeneralLedgerLineDto> Lines);

public sealed record TrialBalanceRowDto(
    Guid AccountId,
    string AccountCode,
    string AccountName,
    string AccountType,
    string NormalBalance,
    decimal OpeningDebit,
    decimal OpeningCredit,
    decimal PeriodDebit,
    decimal PeriodCredit,
    decimal ClosingDebit,
    decimal ClosingCredit);

public sealed record TrialBalanceReportDto(
    DateOnly? FromDate,
    DateOnly? ToDate,
    Guid? FiscalPeriodId,
    string? CurrencyCode,
    IReadOnlyList<TrialBalanceRowDto> Rows,
    decimal TotalOpeningDebit,
    decimal TotalOpeningCredit,
    decimal TotalPeriodDebit,
    decimal TotalPeriodCredit,
    decimal TotalClosingDebit,
    decimal TotalClosingCredit,
    bool IsBalanced);
