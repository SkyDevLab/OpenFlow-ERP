using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Accounting.Domain;

public enum JournalStatus
{
    Draft = 1,
    Submitted = 2,
    Posted = 3,
    Reversed = 4
}

public sealed class JournalEntry : EntityBase
{
    private readonly List<JournalEntryLine> _lines = [];

    private JournalEntry()
    {
    }

    public string JournalNumber { get; private set; } = string.Empty;

    public DateOnly EntryDate { get; private set; }

    public Guid? FiscalPeriodId { get; private set; }

    public string CurrencyCode { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    public string? ReferenceNumber { get; private set; }

    public JournalStatus Status { get; private set; }

    public string SourceModule { get; private set; } = "manual";

    public string? SourceDocumentType { get; private set; }

    public Guid? SourceDocumentId { get; private set; }

    public string? IdempotencyKey { get; private set; }

    public Guid? ReversesJournalId { get; private set; }

    public Guid? ReversedByJournalId { get; private set; }

    public string? ReversalReason { get; private set; }

    public DateTimeOffset? PostedAtUtc { get; private set; }

    public decimal TotalDebit { get; private set; }

    public decimal TotalCredit { get; private set; }

    /// <summary>Optimistic concurrency token, incremented on every state change.</summary>
    public int Version { get; private set; }

    public IReadOnlyCollection<JournalEntryLine> Lines => _lines;

    public bool IsBalanced => TotalDebit == TotalCredit;

    public static JournalEntry CreateDraft(
        string journalNumber,
        DateOnly entryDate,
        string currencyCode,
        string description,
        string? referenceNumber,
        string sourceModule,
        string? sourceDocumentType,
        Guid? sourceDocumentId,
        string? idempotencyKey,
        IEnumerable<JournalLineInput> lines)
    {
        if (string.IsNullOrWhiteSpace(journalNumber))
        {
            throw new AccountingDomainException("Journal number is required.");
        }

        var entry = new JournalEntry
        {
            Id = Guid.NewGuid(),
            JournalNumber = journalNumber,
            CurrencyCode = currencyCode,
            Status = JournalStatus.Draft,
            SourceModule = string.IsNullOrWhiteSpace(sourceModule) ? "manual" : sourceModule.Trim().ToLowerInvariant(),
            SourceDocumentType = sourceDocumentType,
            SourceDocumentId = sourceDocumentId,
            IdempotencyKey = idempotencyKey
        };
        entry.ApplyContent(entryDate, description, referenceNumber, lines);
        return entry;
    }

    public void UpdateDraft(
        DateOnly entryDate,
        string description,
        string? referenceNumber,
        IEnumerable<JournalLineInput> lines)
    {
        EnsureStatus(JournalStatus.Draft, "Only draft journals can be edited.");
        ApplyContent(entryDate, description, referenceNumber, lines);
        Version++;
    }

    public void EnsureDeletable() =>
        EnsureStatus(JournalStatus.Draft, "Only draft journals can be deleted. Posted journals must be reversed.");

    public void Submit()
    {
        EnsureStatus(JournalStatus.Draft, "Only draft journals can be submitted.");
        EnsureBalancedAndComplete();
        Status = JournalStatus.Submitted;
        Version++;
    }

    public void RevertToDraft()
    {
        EnsureStatus(JournalStatus.Submitted, "Only submitted journals can be returned to draft.");
        Status = JournalStatus.Draft;
        Version++;
    }

    public void Post(Guid fiscalPeriodId, DateTimeOffset postedAtUtc)
    {
        if (Status is not (JournalStatus.Draft or JournalStatus.Submitted))
        {
            throw new AccountingDomainException(
                $"A {Status.ToString().ToLowerInvariant()} journal cannot be posted.",
                AccountingErrorKind.Conflict);
        }

        EnsureBalancedAndComplete();
        FiscalPeriodId = fiscalPeriodId;
        PostedAtUtc = postedAtUtc;
        Status = JournalStatus.Posted;
        Version++;
    }

    public void MarkReversed(Guid reversalJournalId)
    {
        if (Status != JournalStatus.Posted)
        {
            throw new AccountingDomainException(
                "Only posted journals can be reversed.",
                AccountingErrorKind.Conflict);
        }

        ReversedByJournalId = reversalJournalId;
        Status = JournalStatus.Reversed;
        Version++;
    }

    public void LinkAsReversalOf(Guid originalJournalId, string? reason)
    {
        ReversesJournalId = originalJournalId;
        ReversalReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }

    private void ApplyContent(
        DateOnly entryDate,
        string description,
        string? referenceNumber,
        IEnumerable<JournalLineInput> lines)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            throw new AccountingDomainException("Journal description is required.");
        }

        if (description.Trim().Length > 500)
        {
            throw new AccountingDomainException("Journal description must not exceed 500 characters.");
        }

        if (entryDate == default)
        {
            throw new AccountingDomainException("Accounting date is required.");
        }

        var input = lines.ToList();
        var newLines = new List<JournalEntryLine>(input.Count);
        var number = 1;
        foreach (var line in input)
        {
            newLines.Add(JournalEntryLine.Create(Id, number++, line));
        }

        EntryDate = entryDate;
        Description = description.Trim();
        ReferenceNumber = string.IsNullOrWhiteSpace(referenceNumber) ? null : referenceNumber.Trim();
        _lines.Clear();
        _lines.AddRange(newLines);
        TotalDebit = newLines.Sum(l => l.Debit);
        TotalCredit = newLines.Sum(l => l.Credit);
    }

    private void EnsureBalancedAndComplete()
    {
        if (_lines.Count < 2)
        {
            throw new AccountingDomainException("A journal requires at least two lines.");
        }

        if (TotalDebit != TotalCredit)
        {
            throw new AccountingDomainException(
                $"Journal is not balanced: debit {TotalDebit:0.####} does not equal credit {TotalCredit:0.####}.");
        }

        if (TotalDebit <= 0)
        {
            throw new AccountingDomainException("Journal total must be greater than zero.");
        }
    }

    private void EnsureStatus(JournalStatus expected, string message)
    {
        if (Status != expected)
        {
            throw new AccountingDomainException(message, AccountingErrorKind.Conflict);
        }
    }
}

public sealed record JournalLineInput(Guid AccountId, string? Description, decimal Debit, decimal Credit);

public sealed class JournalEntryLine : EntityBase
{
    private JournalEntryLine()
    {
    }

    public Guid JournalEntryId { get; private set; }

    public int LineNumber { get; private set; }

    public Guid AccountId { get; private set; }

    public string? Description { get; private set; }

    public decimal Debit { get; private set; }

    public decimal Credit { get; private set; }

    internal static JournalEntryLine Create(Guid journalEntryId, int lineNumber, JournalLineInput input)
    {
        if (input.AccountId == Guid.Empty)
        {
            throw new AccountingDomainException($"Line {lineNumber}: account is required.");
        }

        if (input.Debit < 0 || input.Credit < 0)
        {
            throw new AccountingDomainException($"Line {lineNumber}: amounts cannot be negative.");
        }

        if ((input.Debit > 0) == (input.Credit > 0))
        {
            throw new AccountingDomainException(
                $"Line {lineNumber}: exactly one of debit or credit must be greater than zero.");
        }

        if (decimal.Round(input.Debit, 4) != input.Debit || decimal.Round(input.Credit, 4) != input.Credit)
        {
            throw new AccountingDomainException($"Line {lineNumber}: amounts support at most 4 decimal places.");
        }

        return new JournalEntryLine
        {
            Id = Guid.NewGuid(),
            JournalEntryId = journalEntryId,
            LineNumber = lineNumber,
            AccountId = input.AccountId,
            Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim(),
            Debit = input.Debit,
            Credit = input.Credit
        };
    }
}
