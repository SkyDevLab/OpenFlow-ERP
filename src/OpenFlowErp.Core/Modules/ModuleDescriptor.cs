using System.Text.RegularExpressions;

namespace OpenFlowErp.Core.Modules;

/// <summary>
/// Immutable metadata describing a registered module.
/// </summary>
public sealed partial record ModuleDescriptor
{
    /// <summary>
    /// Module names are lowercase identifiers so they can be used safely as PostgreSQL schema names,
    /// SQLite table prefixes, and route segments.
    /// </summary>
    public const string NamePattern = "^[a-z][a-z0-9_]{0,39}$";

    public ModuleDescriptor(string name, string displayName, Version version)
    {
        if (string.IsNullOrWhiteSpace(name) || !NameRegex().IsMatch(name))
        {
            throw new ArgumentException(
                $"Module name '{name}' is invalid. Names must match '{NamePattern}'.",
                nameof(name));
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ArgumentException($"Module '{name}' must have a non-empty display name.", nameof(displayName));
        }

        ArgumentNullException.ThrowIfNull(version, nameof(version));

        Name = name;
        DisplayName = displayName;
        Version = version;
    }

    public string Name { get; }

    public string DisplayName { get; }

    public Version Version { get; }

    /// <summary>
    /// Creates a validated descriptor from a module instance.
    /// </summary>
    public static ModuleDescriptor FromModule(IModule module)
    {
        ArgumentNullException.ThrowIfNull(module);
        return new ModuleDescriptor(module.Name, module.DisplayName, module.Version);
    }

    [GeneratedRegex(NamePattern, RegexOptions.CultureInvariant)]
    private static partial Regex NameRegex();
}
