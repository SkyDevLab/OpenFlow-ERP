namespace OpenFlowErp.Modules.Identity.Domain;

/// <summary>
/// Associates a <see cref="Role"/> with a <see cref="Permission"/>.
/// </summary>
public sealed class RolePermission
{
    private RolePermission()
    {
    }

    public RolePermission(Guid roleId, Guid permissionId, DateTimeOffset grantedAtUtc)
    {
        if (roleId == Guid.Empty)
        {
            throw new IdentityDomainException("RoleId is required.");
        }

        if (permissionId == Guid.Empty)
        {
            throw new IdentityDomainException("PermissionId is required.");
        }

        RoleId = roleId;
        PermissionId = permissionId;
        GrantedAtUtc = grantedAtUtc;
    }

    public Guid RoleId { get; private set; }

    public Guid PermissionId { get; private set; }

    public DateTimeOffset GrantedAtUtc { get; private set; }
}
