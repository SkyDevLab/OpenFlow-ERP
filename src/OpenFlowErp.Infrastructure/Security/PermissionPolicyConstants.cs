using OpenFlowErp.Core.Security;

namespace OpenFlowErp.Infrastructure.Security;

public static class PermissionPolicyConstants
{
    public const string PolicyPrefix = "Permission:";

    public static string GetPolicyName(string permissionCode)
    {
        if (!PermissionDefinition.IsValidCode(permissionCode))
        {
            throw new ArgumentException(
                $"Permission code '{permissionCode}' is invalid.",
                nameof(permissionCode));
        }

        return PolicyPrefix + permissionCode;
    }

    public static bool TryParsePermission(string? policyName, out string permissionCode)
    {
        permissionCode = string.Empty;

        if (string.IsNullOrWhiteSpace(policyName)
            || !policyName.StartsWith(PolicyPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var candidate = policyName[PolicyPrefix.Length..];
        if (!PermissionDefinition.IsValidCode(candidate))
        {
            return false;
        }

        permissionCode = candidate;
        return true;
    }
}
