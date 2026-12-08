using OpenFlowErp.Core.Security;

namespace OpenFlowErp.Modules.Identity;

public static class IdentityPermissions
{
    public const string ModuleName = "identity";

    public const string UsersRead = "identity.users.read";
    public const string UsersManage = "identity.users.manage";
    public const string RolesRead = "identity.roles.read";
    public const string RolesManage = "identity.roles.manage";
    public const string RolesAssign = "identity.roles.assign";

    public static IReadOnlyCollection<PermissionDefinition> All { get; } =
    [
        new(UsersRead, ModuleName, "Read Users", "View user accounts and profile details."),
        new(UsersManage, ModuleName, "Manage Users", "Create, activate, and deactivate user accounts."),
        new(RolesRead, ModuleName, "Read Roles & Permissions", "View roles and registered permissions."),
        new(RolesManage, ModuleName, "Manage Roles", "Create, update, and configure role permissions."),
        new(RolesAssign, ModuleName, "Assign User Roles", "Assign or remove roles on user accounts.")
    ];
}
