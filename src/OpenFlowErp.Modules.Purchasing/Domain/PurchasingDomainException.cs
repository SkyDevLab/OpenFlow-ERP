namespace OpenFlowErp.Modules.Purchasing.Domain;

public enum PurchasingErrorKind
{
    Validation = 1,
    NotFound = 2,
    Conflict = 3
}

public sealed class PurchasingDomainException : Exception
{
    public PurchasingDomainException(PurchasingErrorKind kind, string message)
        : base(message)
    {
        Kind = kind;
    }

    public PurchasingErrorKind Kind { get; }
}
