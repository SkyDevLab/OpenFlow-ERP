namespace OpenFlowErp.Modules.Accounting.Application;

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

public sealed record AccountDto(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    string Type,
    string NormalBalance,
    Guid? ParentAccountId,
    bool IsActive,
    bool IsControlAccount,
    string? ControlAccountType,
    bool HasChildren,
    bool IsPostable);

public sealed record AccountTreeNodeDto(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    string Type,
    string NormalBalance,
    Guid? ParentAccountId,
    bool IsActive,
    bool IsControlAccount,
    string? ControlAccountType,
    bool HasChildren,
    bool IsPostable,
    IReadOnlyList<AccountTreeNodeDto> Children);

public sealed record CreateAccountRequest(
    string Code,
    string Name,
    string? Description,
    string Type,
    Guid? ParentAccountId,
    bool IsControlAccount,
    string? ControlAccountType);

public sealed record UpdateAccountRequest(
    string Name,
    string? Description,
    Guid? ParentAccountId,
    bool IsControlAccount,
    string? ControlAccountType);

public sealed record JournalEntryDto(
    Guid Id,
    string JournalNumber,
    DateOnly EntryDate,
    Guid? FiscalPeriodId,
    string CurrencyCode,
    string Description,
    string? ReferenceNumber,
    string Status,
    string SourceModule,
    decimal TotalDebit,
    decimal TotalCredit,
    Guid? ReversesJournalId,
    Guid? ReversedByJournalId,
    DateTimeOffset? PostedAtUtc,
    DateTimeOffset CreatedAtUtc);

public sealed record JournalEntryLineDto(
    Guid Id,
    int LineNumber,
    Guid AccountId,
    string AccountCode,
    string AccountName,
    string? Description,
    decimal Debit,
    decimal Credit);

public sealed record JournalEntryDetailDto(
    Guid Id,
    string JournalNumber,
    DateOnly EntryDate,
    Guid? FiscalPeriodId,
    string CurrencyCode,
    string Description,
    string? ReferenceNumber,
    string Status,
    string SourceModule,
    decimal TotalDebit,
    decimal TotalCredit,
    Guid? ReversesJournalId,
    Guid? ReversedByJournalId,
    DateTimeOffset? PostedAtUtc,
    DateTimeOffset CreatedAtUtc,
    string? ReversalReason,
    IReadOnlyList<JournalEntryLineDto> Lines);

public sealed record JournalLineRequest(Guid AccountId, string? Description, decimal Debit, decimal Credit);

public sealed record SaveJournalRequest(
    DateOnly EntryDate,
    string Description,
    string? ReferenceNumber,
    IReadOnlyList<JournalLineRequest> Lines);

public sealed record ReverseJournalRequest(DateOnly? ReversalDate, string? Reason);
