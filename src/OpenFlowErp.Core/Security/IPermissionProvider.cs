namespace OpenFlowErp.Core.Security;

/// <summary>
/// Implemented by modules to declare the permissions they own.
/// </summary>
public interface IPermissionProvider
{
    /// <summary>
    /// Gets the machine-readable module name owning these permissions (e.g. <c>inventory</c>).
    /// </summary>
    string ModuleName { get; }

    /// <summary>
    /// Returns the permissions declared by this module.
    /// </summary>
    IReadOnlyCollection<PermissionDefinition> GetPermissions();
}
