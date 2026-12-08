using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Core.Modules;

namespace OpenFlowErp.Tests.Architecture;

/// <summary>
/// Proves that the dependency rules in <see cref="DependencyRulesTests"/> run over exactly the modules the API
/// composes. The expected set comes from the API itself (project graph, compiled references and the modules its
/// host actually registers), not from the test output folder that the rules scan.
/// </summary>
public sealed class ModuleCoverageTests(ModuleCoverageTests.ApiHostFixture host) : IClassFixture<ModuleCoverageTests.ApiHostFixture>
{
    [Fact]
    public void EveryModuleComposedByTheApi_IsValidatedByArchitectureRules()
    {
        var projectReferenced = ModuleInventory.ProjectReferencedModules(ModuleInventory.ApiProjectPath);
        var assemblyReferenced = ModuleInventory.AssemblyReferencedModules(typeof(Program).Assembly);
        var registered = host.RegisteredModuleAssemblies;

        Assert.NotEmpty(projectReferenced);
        Assert.NotEmpty(registered);
        Assert.True(registered.IsSubsetOf(projectReferenced),
            $"Registered modules [{string.Join(", ", registered)}] must be referenced by the API project.");

        var expected = projectReferenced.Union(assemblyReferenced).Union(registered);
        var validated = DependencyRulesTests.ModuleAssemblies().Select(a => a.GetName().Name!);

        var coverage = ModuleCoverage.Compare(expected, validated);

        Assert.True(coverage.IsComplete, coverage.Describe());
    }

    [Fact]
    public void Compare_ReportsModuleComposedByApiButNotValidated()
    {
        var coverage = ModuleCoverage.Compare(
            expected: ["OpenFlowErp.Modules.Identity", "OpenFlowErp.Modules.Inventory"],
            validated: ["OpenFlowErp.Modules.Identity"]);

        Assert.False(coverage.IsComplete);
        Assert.Equal(["OpenFlowErp.Modules.Inventory"], coverage.Missing);
        Assert.Empty(coverage.Unexpected);
        Assert.Contains("OpenFlowErp.Modules.Inventory", coverage.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public void Compare_ReportsValidatedModuleNotComposedByApi()
    {
        var coverage = ModuleCoverage.Compare(
            expected: ["OpenFlowErp.Modules.Identity"],
            validated: ["OpenFlowErp.Modules.Identity", "OpenFlowErp.Modules.Stale"]);

        Assert.False(coverage.IsComplete);
        Assert.Empty(coverage.Missing);
        Assert.Equal(["OpenFlowErp.Modules.Stale"], coverage.Unexpected);
    }

    [Fact]
    public void Compare_IsCompleteWhenSetsMatch()
    {
        string[] modules = ["OpenFlowErp.Modules.A", "OpenFlowErp.Modules.B.Contracts"];

        Assert.True(ModuleCoverage.Compare(modules, modules.Reverse()).IsComplete);
    }

    [Fact]
    public void ProjectReferencedModules_FollowsTransitiveProjectReferences()
    {
        var root = Directory.CreateTempSubdirectory("openerp_arch_");
        try
        {
            WriteProject(root.FullName, "Host", "..\\OpenFlowErp.Modules.A\\OpenFlowErp.Modules.A.csproj", "..\\Infra\\Infra.csproj");
            WriteProject(root.FullName, "OpenFlowErp.Modules.A", "../OpenFlowErp.Modules.B.Contracts/OpenFlowErp.Modules.B.Contracts.csproj", "..\\Infra\\Infra.csproj");
            WriteProject(root.FullName, "OpenFlowErp.Modules.B.Contracts");
            WriteProject(root.FullName, "Infra");

            var modules = ModuleInventory.ProjectReferencedModules(Path.Combine(root.FullName, "Host", "Host.csproj"));

            Assert.Equal(["OpenFlowErp.Modules.A", "OpenFlowErp.Modules.B.Contracts"], modules);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static void WriteProject(string root, string name, params string[] references)
    {
        var directory = Directory.CreateDirectory(Path.Combine(root, name));
        var items = string.Concat(references.Select(r => $"<ProjectReference Include=\"{r}\" />"));
        File.WriteAllText(
            Path.Combine(directory.FullName, $"{name}.csproj"),
            $"<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup>{items}</ItemGroup></Project>");
    }

    /// <summary>
    /// Starts the real API host (no migrations, in-memory SQLite) to read the modules it registers.
    /// </summary>
    public sealed class ApiHostFixture : WebApplicationFactory<Program>
    {
        public IReadOnlySet<string> RegisteredModuleAssemblies => Services.GetServices<IModule>()
            .Select(m => m.GetType().Assembly.GetName().Name!)
            .ToHashSet(StringComparer.Ordinal);

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "Sqlite",
                ["Database:ConnectionString"] = "Data Source=:memory:",
                ["Database:AutoMigrateOnStartup"] = "false"
            }));
        }
    }
}
