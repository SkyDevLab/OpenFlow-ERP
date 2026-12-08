namespace OpenFlowErp.Core.Security;

/// <summary>
/// Validates permission providers and builds a deduplicated, ownership-verified permission catalog.
/// </summary>
public static class PermissionCatalogValidator
{
    public static IReadOnlyList<PermissionDefinition> Validate(IEnumerable<IPermissionProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);

        var seenCodes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<PermissionDefinition>();

        foreach (var provider in providers)
        {
            ArgumentNullException.ThrowIfNull(provider);

            if (string.IsNullOrWhiteSpace(provider.ModuleName))
            {
                throw new InvalidOperationException(
                    $"Permission provider '{provider.GetType().FullName}' has an empty ModuleName.");
            }

            var permissions = provider.GetPermissions()
                ?? throw new InvalidOperationException(
                    $"Permission provider '{provider.GetType().FullName}' returned null permissions.");

            foreach (var permission in permissions)
            {
                ArgumentNullException.ThrowIfNull(permission);

                if (!string.Equals(permission.ModuleName, provider.ModuleName, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"Permission '{permission.Code}' declares module '{permission.ModuleName}', " +
                        $"which does not match provider '{provider.ModuleName}' ({provider.GetType().Name}).");
                }

                if (seenCodes.TryGetValue(permission.Code, out var existingOwner))
                {
                    throw new InvalidOperationException(
                        $"Duplicate permission code '{permission.Code}' declared by '{provider.ModuleName}' " +
                        $"(already declared by '{existingOwner}').");
                }

                seenCodes.Add(permission.Code, provider.ModuleName);
                result.Add(permission);
            }
        }

        return result.AsReadOnly();
    }
}
