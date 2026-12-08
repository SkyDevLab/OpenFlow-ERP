using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Identity.Domain;

/// <summary>
/// Represents an RBAC role that aggregates permissions.
/// </summary>
public sealed class Role : EntityBase
{
    private Role()
    {
    }

    public Role(string name, string? description = null, bool isSystemRole = false)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new IdentityDomainException("Role name is required.");
        }

        Name = name.Trim();
        NormalizedName = NormalizeName(name);
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        IsSystemRole = isSystemRole;
        IsActive = true;
    }

    public string Name { get; private set; } = string.Empty;

    public string NormalizedName { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public bool IsSystemRole { get; private set; }

    public bool IsActive { get; private set; }

    public static string NormalizeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new IdentityDomainException("Role name is required.");
        }

        return name.Trim().ToUpperInvariant();
    }

    public void Update(string name, string? description)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new IdentityDomainException("Role name is required.");
        }

        var nextNormalized = NormalizeName(name);
        if (IsSystemRole && !string.Equals(NormalizedName, nextNormalized, StringComparison.Ordinal))
        {
            throw new IdentityDomainException("System role names cannot be modified.");
        }

        Name = name.Trim();
        NormalizedName = nextNormalized;
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
    }

    public void Deactivate()
    {
        if (IsSystemRole)
        {
            throw new IdentityDomainException("System roles cannot be deactivated.");
        }

        IsActive = false;
    }

    public void Activate() => IsActive = true;

    public void EnsureCanDelete()
    {
        if (IsSystemRole)
        {
            throw new IdentityDomainException("System roles cannot be deleted.");
        }
    }
}
