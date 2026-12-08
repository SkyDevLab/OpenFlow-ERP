using OpenFlowErp.Core.Security;

namespace OpenFlowErp.Infrastructure.Security;

/// <summary>
/// Validated catalog of all permissions declared by registered modules.
/// </summary>
public sealed class PermissionCatalog
{
    public PermissionCatalog(IEnumerable<IPermissionProvider> providers)
    {
        Permissions = PermissionCatalogValidator.Validate(providers);
    }

    public IReadOnlyList<PermissionDefinition> Permissions { get; }
}
