using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Identity;
using OpenFlowErp.Modules.Identity.Persistence;

namespace OpenFlowErp.Tests.Unit;

public sealed class DatabaseConfigurationTests
{
    private static IConfiguration BuildConfiguration(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(v => v.Key, v => v.Value))
            .Build();

    [Fact]
    public void AddDatabaseInfrastructure_DefaultsToPostgresProvider()
    {
        var services = new ServiceCollection();
        var configuration = BuildConfiguration(("Database:ConnectionString", "Host=localhost;Database=openerp"));

        services.AddDatabaseInfrastructure(configuration);
        services.AddModule<IdentityModule>(configuration);

        using var provider = services.BuildServiceProvider();
        Assert.Equal(DatabaseProvider.PostgreSQL, provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.Provider);

        using var scope = provider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        Assert.IsType<PostgresIdentityDbContext>(dbContext);
        Assert.True(dbContext.Database.IsNpgsql());
        Assert.Equal(DatabaseProvider.PostgreSQL, dbContext.Provider);
    }

    [Fact]
    public void AddModule_ConfiguresPostgresModuleContext()
    {
        var services = new ServiceCollection();
        var configuration = BuildConfiguration(
            ("Database:Provider", "PostgreSQL"),
            ("Database:ConnectionString", "Host=localhost;Database=openerp"));

        services.AddDatabaseInfrastructure(configuration);
        services.AddModule<IdentityModule>(configuration);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        Assert.IsType<PostgresIdentityDbContext>(dbContext);
        Assert.True(dbContext.Database.IsNpgsql());

        var registration = Assert.Single(provider.GetServices<ModuleDbContextRegistration>());
        Assert.Equal("identity", registration.Schema);
        Assert.Equal(typeof(IdentityDbContext), registration.ContextType);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void AddDatabaseInfrastructure_ThrowsWhenConnectionStringIsMissing(string? connectionString)
    {
        var services = new ServiceCollection();
        var configuration = BuildConfiguration(
            ("Database:Provider", "PostgreSQL"),
            ("Database:ConnectionString", connectionString));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            services.AddDatabaseInfrastructure(configuration));

        Assert.Contains("Database:ConnectionString", ex.Message);
        Assert.Contains("Database__ConnectionString", ex.Message);
    }

    [Fact]
    public void AddModule_ThrowsWhenModuleDatabaseConfigurationIsMissing()
    {
        var services = new ServiceCollection();

        Assert.Throws<InvalidOperationException>(() =>
            services.AddModule<IdentityModule>(new ConfigurationBuilder().Build()));
    }

    [Fact]
    public void DatabaseOptions_RejectsUndefinedProvider()
    {
        var options = new DatabaseOptions { Provider = (DatabaseProvider)42, ConnectionString = "x" };

        Assert.Throws<InvalidOperationException>(options.Validate);
    }

    [Theory]
    [InlineData(DatabaseProvider.PostgreSQL, "__EFMigrationsHistory", "identity")]
    [InlineData(DatabaseProvider.Sqlite, "__EFMigrationsHistory_identity", null)]
    public void ModuleDbContextOptions_IsolatesMigrationHistoryPerModule(
        DatabaseProvider provider,
        string expectedTable,
        string? expectedSchema)
    {
        var (table, schema) = ModuleDbContextOptions.GetMigrationsHistoryTable(provider, "identity");

        Assert.Equal(expectedTable, table);
        Assert.Equal(expectedSchema, schema);
    }
}
