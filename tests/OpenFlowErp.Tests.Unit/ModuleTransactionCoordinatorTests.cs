using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;

namespace OpenFlowErp.Tests.Unit;

public sealed class ModuleTransactionCoordinatorTests
{
    [Fact]
    public async Task BeginTransactionAsync_RejectsSqliteProvider()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "Sqlite",
                ["Database:ConnectionString"] = "Data Source=:memory:"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDatabaseInfrastructure(configuration);

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var coordinator = scope.ServiceProvider.GetRequiredService<IModuleTransactionCoordinator>();

        Assert.False(coordinator.HasActiveTransaction);
        await Assert.ThrowsAsync<NotSupportedException>(() => coordinator.BeginTransactionAsync());
    }

    [Fact]
    public void AddDatabaseInfrastructure_RegistersScopedTransactionCoordinator()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "PostgreSQL",
                ["Database:ConnectionString"] = "Host=localhost;Database=unused"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDatabaseInfrastructure(configuration);

        using var provider = services.BuildServiceProvider();
        using var scope1 = provider.CreateScope();
        using var scope2 = provider.CreateScope();

        var c1 = scope1.ServiceProvider.GetRequiredService<IModuleTransactionCoordinator>();
        var c1Again = scope1.ServiceProvider.GetRequiredService<IModuleTransactionCoordinator>();
        var c2 = scope2.ServiceProvider.GetRequiredService<IModuleTransactionCoordinator>();

        Assert.Same(c1, c1Again);
        Assert.NotSame(c1, c2);
    }
}
