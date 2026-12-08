using System.Text.RegularExpressions;
using OpenFlowErp.Core.Modules;

namespace OpenFlowErp.Core.Security;

/// <summary>
/// Immutable, module-owned permission definition.
/// </summary>
public sealed partial record PermissionDefinition
{
    /// <summary>
    /// Permission codes use lowercase dot-separated segments (e.g. <c>inventory.products.read</c>).
    /// </summary>
    public const string CodePattern = "^[a-z][a-z0-9_]{0,39}(\\.[a-z][a-z0-9_]{0,39}){1,3}$";

    public PermissionDefinition(string code, string moduleName, string displayName, string description)
    {
        if (string.IsNullOrWhiteSpace(moduleName) || !ModuleNameRegex().IsMatch(moduleName))
        {
            throw new ArgumentException(
                $"Module name '{moduleName}' is invalid. Names must match '{ModuleDescriptor.NamePattern}'.",
                nameof(moduleName));
        }

        if (string.IsNullOrWhiteSpace(code) || !IsValidCode(code))
        {
            throw new ArgumentException(
                $"Permission code '{code}' is invalid. Codes must match '{CodePattern}'.",
                nameof(code));
        }

        if (!code.StartsWith(moduleName + ".", StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"Permission code '{code}' must be prefixed with owning module '{moduleName}.'.",
                nameof(code));
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ArgumentException(
                $"Permission '{code}' must have a non-empty display name.",
                nameof(displayName));
        }

        if (string.IsNullOrWhiteSpace(description))
        {
            throw new ArgumentException(
                $"Permission '{code}' must have a non-empty description.",
                nameof(description));
        }

        Code = code;
        ModuleName = moduleName;
        DisplayName = displayName.Trim();
        Description = description.Trim();
    }

    public string Code { get; }

    public string ModuleName { get; }

    public string DisplayName { get; }

    public string Description { get; }

    public static bool IsValidCode(string? code) =>
        !string.IsNullOrWhiteSpace(code) && CodeRegex().IsMatch(code);

    [GeneratedRegex(CodePattern, RegexOptions.CultureInvariant)]
    private static partial Regex CodeRegex();

    [GeneratedRegex(ModuleDescriptor.NamePattern, RegexOptions.CultureInvariant)]
    private static partial Regex ModuleNameRegex();
}
