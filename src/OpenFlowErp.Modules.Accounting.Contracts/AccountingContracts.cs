namespace OpenFlowErp.Modules.Accounting.Contracts;

public sealed record AccountSummaryDto(
    Guid Id,
    string Code,
    string Name,
    string Type,
    bool IsActive,
    bool IsPostable);

/// <summary>
/// A single debit or credit line of a system-originated journal. Exactly one of <see cref="Debit"/> or
/// <see cref="Credit"/> must be greater than zero. Amounts are in the company base currency (max 4 decimals).
/// </summary>
public sealed record PostJournalLineCommand(
    string AccountCode,
    decimal Debit,
    decimal Credit,
    string? Description = null);

/// <summary>
/// Request from another module to create and post a balanced journal atomically.
/// </summary>
public sealed record PostJournalCommand(
    DateOnly EntryDate,
    string Description,
    string SourceModule,
    string? SourceDocumentType,
    Guid? SourceDocumentId,
    string? ReferenceNumber,
    IReadOnlyList<PostJournalLineCommand> Lines);

public sealed record PostedJournalDto(
    Guid JournalEntryId,
    string JournalNumber,
    DateOnly EntryDate,
    Guid FiscalPeriodId,
    decimal TotalDebit,
    decimal TotalCredit,
    bool IsReplay);

public sealed record ReverseJournalCommand(
    string Reason,
    DateOnly? ReversalDate = null);

public interface IAccountingQueryService
{
    Task<AccountSummaryDto?> GetAccountByCodeAsync(string code, CancellationToken ct = default);

    Task<AccountSummaryDto?> GetControlAccountAsync(string controlAccountType, CancellationToken ct = default);
}

/// <summary>
/// Posts and reverses journals on behalf of other modules. When called inside an active shared module transaction
/// the journal joins it, so the business document, payment, and journal commit or roll back together.
/// </summary>
public interface IAccountingPostingService
{
    /// <summary>
    /// Creates and posts a journal. Replaying the same <paramref name="idempotencyKey"/> returns the original
    /// journal without creating another one.
    /// </summary>
    Task<PostedJournalDto> PostJournalAsync(
        string idempotencyKey,
        PostJournalCommand command,
        CancellationToken ct = default);

    /// <summary>
    /// Reverses a previously posted journal atomically by creating and posting a compensating reversal journal.
    /// </summary>
    Task<PostedJournalDto> ReverseJournalAsync(
        Guid journalEntryId,
        ReverseJournalCommand command,
        CancellationToken ct = default);
}
