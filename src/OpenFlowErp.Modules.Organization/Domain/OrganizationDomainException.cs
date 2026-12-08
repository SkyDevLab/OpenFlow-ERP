namespace OpenFlowErp.Modules.Organization.Domain;

public enum OrganizationErrorKind
{
    Validation = 0,
    NotFound = 1,
    Conflict = 2
}

public sealed class OrganizationDomainException : Exception
{
    public OrganizationDomainException(string message, OrganizationErrorKind kind = OrganizationErrorKind.Validation)
        : base(message)
    {
        Kind = kind;
    }

    public OrganizationErrorKind Kind { get; }
}
