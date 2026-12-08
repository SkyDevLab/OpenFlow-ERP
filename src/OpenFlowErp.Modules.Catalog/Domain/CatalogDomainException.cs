namespace OpenFlowErp.Modules.Catalog.Domain;

public enum CatalogErrorKind
{
    Validation = 0,
    NotFound = 1,
    Conflict = 2
}

public sealed class CatalogDomainException : Exception
{
    public CatalogDomainException(string message, CatalogErrorKind kind = CatalogErrorKind.Validation)
        : base(message)
    {
        Kind = kind;
    }

    public CatalogErrorKind Kind { get; }
}
