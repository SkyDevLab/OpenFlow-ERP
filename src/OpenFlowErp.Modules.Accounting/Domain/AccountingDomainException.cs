namespace OpenFlowErp.Modules.Accounting.Domain;

public enum AccountingErrorKind
{
    Validation = 1,
    NotFound = 2,
    Conflict = 3
}

public sealed class AccountingDomainException : Exception
{
    public AccountingDomainException(string message, AccountingErrorKind kind = AccountingErrorKind.Validation)
        : base(message)
    {
        Kind = kind;
    }

    public AccountingErrorKind Kind { get; }
}
