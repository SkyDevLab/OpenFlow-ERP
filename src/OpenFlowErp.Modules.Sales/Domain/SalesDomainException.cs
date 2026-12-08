namespace OpenFlowErp.Modules.Sales.Domain;

public enum SalesErrorKind
{
    Validation = 1,
    NotFound = 2,
    Conflict = 3
}

public sealed class SalesDomainException : Exception
{
    public SalesDomainException(string message, SalesErrorKind kind = SalesErrorKind.Validation)
        : base(message)
    {
        Kind = kind;
    }

    public SalesErrorKind Kind { get; }
}
