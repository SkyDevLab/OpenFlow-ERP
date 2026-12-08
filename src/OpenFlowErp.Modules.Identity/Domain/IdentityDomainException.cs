namespace OpenFlowErp.Modules.Identity.Domain;

/// <summary>
/// Represents a domain or business-rule violation within the Identity module.
/// </summary>
public sealed class IdentityDomainException : Exception
{
    public IdentityDomainException(string message)
        : base(message)
    {
    }
}
