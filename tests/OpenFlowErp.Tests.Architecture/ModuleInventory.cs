using System.Reflection;
using System.Xml.Linq;

namespace OpenFlowErp.Tests.Architecture;

/// <summary>
/// Difference between the module assemblies the API composes and the module assemblies the
/// architecture rules actually validate.
/// </summary>
public sealed record ModuleCoverage(IReadOnlyList<string> Missing, IReadOnlyList<string> Unexpected)
{
    public bool IsComplete => Missing.Count == 0 && Unexpected.Count == 0;

    public static ModuleCoverage Compare(IEnumerable<string> expected, IEnumerable<string> validated)
    {
        var expectedSet = new SortedSet<string>(expected, StringComparer.Ordinal);
        var validatedSet = new SortedSet<string>(validated, StringComparer.Ordinal);

        return new ModuleCoverage([.. expectedSet.Except(validatedSet)], [.. validatedSet.Except(expectedSet)]);
    }

    public string Describe() =>
        $"Missing from architecture validation (composed by the API): [{string.Join(", ", Missing)}]. " +
        $"Validated but not composed by the API: [{string.Join(", ", Unexpected)}]. " +
        "Every module the API references or registers must be validated, and nothing else: reference new modules " +
        "only through the API project, and rebuild cleanly if a removed module's assembly is still in the output.";
}

/// <summary>
/// Discovers the module assemblies composed by the API from sources independent of the test output folder.
/// Assembly names are assumed to equal project file names (no <c>AssemblyName</c> overrides in this repository).
/// </summary>
internal static class ModuleInventory
{
    public const string ModulePrefix = "OpenFlowErp.Modules.";
    private const string SolutionPrefix = "OpenFlowErp.";

    public static string ApiProjectPath =>
        Path.Combine(FindRepositoryRoot(AppContext.BaseDirectory), "src", "OpenFlowErp.Api", "OpenFlowErp.Api.csproj");

    public static string FindRepositoryRoot(string startDirectory)
    {
        for (var directory = new DirectoryInfo(startDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "OpenFlowErp.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException($"OpenFlowErp.sln was not found above '{startDirectory}'.");
    }

    /// <summary>
    /// Module project names reachable from <paramref name="projectPath"/> through <c>ProjectReference</c> items,
    /// including transitive references (e.g. another module's <c>.Contracts</c> project).
    /// </summary>
    public static IReadOnlySet<string> ProjectReferencedModules(string projectPath)
    {
        var modules = new SortedSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        pending.Push(Path.GetFullPath(projectPath));

        while (pending.TryPop(out var current))
        {
            if (!visited.Add(current))
            {
                continue;
            }

            if (!File.Exists(current))
            {
                throw new FileNotFoundException($"Referenced project '{current}' does not exist.", current);
            }

            var directory = Path.GetDirectoryName(current)!;
            var includes = XDocument.Load(current).Descendants()
                .Where(e => e.Name.LocalName == "ProjectReference")
                .Select(e => (string?)e.Attribute("Include"))
                .OfType<string>();

            foreach (var include in includes)
            {
                var referenced = Path.GetFullPath(Path.Combine(directory, include.Replace('\\', Path.DirectorySeparatorChar)));
                var name = Path.GetFileNameWithoutExtension(referenced);
                if (name.StartsWith(ModulePrefix, StringComparison.Ordinal))
                {
                    modules.Add(name);
                }

                pending.Push(referenced);
            }
        }

        return modules;
    }

    /// <summary>
    /// Module assemblies the compiled <paramref name="root"/> assembly references, directly or through other
    /// solution assemblies.
    /// </summary>
    public static IReadOnlySet<string> AssemblyReferencedModules(Assembly root)
    {
        var modules = new SortedSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<Assembly>();
        pending.Push(root);

        while (pending.TryPop(out var current))
        {
            foreach (var reference in current.GetReferencedAssemblies())
            {
                var name = reference.Name!;
                if (!name.StartsWith(SolutionPrefix, StringComparison.Ordinal) || !visited.Add(name))
                {
                    continue;
                }

                if (name.StartsWith(ModulePrefix, StringComparison.Ordinal))
                {
                    modules.Add(name);
                }

                pending.Push(Assembly.Load(reference));
            }
        }

        return modules;
    }
}
