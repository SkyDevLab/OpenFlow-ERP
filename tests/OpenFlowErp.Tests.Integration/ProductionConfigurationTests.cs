using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Catalog;
using OpenFlowErp.Modules.Catalog.Persistence;
using OpenFlowErp.Modules.Identity;
using OpenFlowErp.Modules.Identity.Persistence;
using OpenFlowErp.Modules.Inventory;
using OpenFlowErp.Modules.Inventory.Persistence;
using OpenFlowErp.Modules.Organization;

namespace OpenFlowErp.Tests.Integration;

public sealed class ProductionConfigurationTests
{
    [Fact]
    public void ProductionHost_FailsFast_WhenConnectionStringIsMissing()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Database:ConnectionString"] = "" }));
        });

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        var root = ex;
        while (root is not InvalidOperationException && root.InnerException is not null)
        {
            root = root.InnerException;
        }

        Assert.IsType<InvalidOperationException>(root);
        Assert.Contains("Database:ConnectionString", root.Message);
    }

    [Fact]
    public void ProductionHost_FailsFast_WhenProviderIsSqlite()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Database:Provider", "Sqlite");
            builder.UseSetting("Database:ConnectionString", "Data Source=:memory:");
            builder.UseSetting("Database:AutoMigrateOnStartup", "false");
            builder.UseSetting("Identity:Jwt:SigningKey", "prod-test-signing-key-at-least-32-bytes-long!");
        });

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        var root = ex;
        while (root is not InvalidOperationException && root.InnerException is not null)
        {
            root = root.InnerException;
        }

        Assert.IsType<InvalidOperationException>(root);
        Assert.Contains("PostgreSQL", root.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ProductionConfig_WithPostgres_DoesNotRegisterSqliteDbContexts()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "PostgreSQL",
                ["Database:ConnectionString"] = "Host=localhost;Database=unused;Username=unused;Password=unused",
                ["Database:AutoMigrateOnStartup"] = "false",
                ["Identity:Jwt:SigningKey"] = "prod-test-signing-key-at-least-32-bytes-long!"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDatabaseInfrastructure(configuration);
        services.AddModule<IdentityModule>(configuration);
        services.AddModule<OrganizationModule>(configuration);
        services.AddModule<CatalogModule>(configuration);
        services.AddModule<InventoryModule>(configuration);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.Null(scope.ServiceProvider.GetService<SqliteIdentityDbContext>());
        Assert.Null(scope.ServiceProvider.GetService<SqliteCatalogDbContext>());
        Assert.Null(scope.ServiceProvider.GetService<SqliteInventoryDbContext>());
        Assert.NotNull(scope.ServiceProvider.GetService<PostgresIdentityDbContext>());
        Assert.NotNull(scope.ServiceProvider.GetService<PostgresCatalogDbContext>());
        Assert.NotNull(scope.ServiceProvider.GetService<PostgresInventoryDbContext>());
    }

    [Fact]
    public void AppSettingsFiles_ContainNoDatabaseCredentials()
    {
        var apiDirectory = FindApiProjectDirectory();
        var files = Directory.GetFiles(apiDirectory, "appsettings*.json");
        Assert.NotEmpty(files);

        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("Password", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Pwd=", text, StringComparison.OrdinalIgnoreCase);
        }

        using var production = JsonDocument.Parse(File.ReadAllText(Path.Combine(apiDirectory, "appsettings.Production.json")));
        var database = production.RootElement.GetProperty("Database");
        Assert.Equal("PostgreSQL", database.GetProperty("Provider").GetString());
        Assert.False(database.TryGetProperty("ConnectionString", out _));
    }

    private static string FindApiProjectDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "OpenFlowErp.Api");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate src/OpenFlowErp.Api from the test output directory.");
    }
}
