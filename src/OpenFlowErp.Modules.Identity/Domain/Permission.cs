using OpenFlowErp.Core.Domain;
using OpenFlowErp.Core.Security;

namespace OpenFlowErp.Modules.Identity.Domain;

/// <summary>
/// Persisted permission synchronized from module <see cref="IPermissionProvider"/> declarations.
/// </summary>
public sealed class Permission : EntityBase
{
    private Permission()
    {
    }

    public Permission(string code, string moduleName, string displayName, string description)
    {
        var validated = new PermissionDefinition(code, moduleName, displayName, description);
        Code = validated.Code;
        ModuleName = validated.ModuleName;
        DisplayName = validated.DisplayName;
        Description = validated.Description;
        IsObsolete = false;
    }

    public string Code { get; private set; } = string.Empty;

    public string ModuleName { get; private set; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    public bool IsObsolete { get; private set; }

    public static Permission FromDefinition(PermissionDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return new Permission(definition.Code, definition.ModuleName, definition.DisplayName, definition.Description);
    }

    public void SynchronizeFromDefinition(PermissionDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        if (!string.Equals(Code, definition.Code, StringComparison.Ordinal)
            || !string.Equals(ModuleName, definition.ModuleName, StringComparison.Ordinal))
        {
            throw new IdentityDomainException(
                $"Cannot synchronize permission '{Code}' ({ModuleName}) with '{definition.Code}' ({definition.ModuleName}).");
        }

        DisplayName = definition.DisplayName;
        Description = definition.Description;
        IsObsolete = false;
    }

    public void MarkObsolete() => IsObsolete = true;
}
