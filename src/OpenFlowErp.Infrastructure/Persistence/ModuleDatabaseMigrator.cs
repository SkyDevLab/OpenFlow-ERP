using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace OpenFlowErp.Infrastructure.Persistence;

/// <summary>
/// Applies or inspects migrations for every registered module DbContext. Each module keeps its own
/// migration history table, so modules migrate independently.
/// </summary>
public sealed class ModuleDatabaseMigrator
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IEnumerable<ModuleDbContextRegistration> _registrations;
    private readonly ILogger<ModuleDatabaseMigrator> _logger;

    public ModuleDatabaseMigrator(
        IServiceProvider serviceProvider,
        IEnumerable<ModuleDbContextRegistration> registrations,
        ILogger<ModuleDatabaseMigrator> logger)
    {
        _serviceProvider = serviceProvider;
        _registrations = registrations;
        _logger = logger;
    }

    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        foreach (var registration in _registrations)
        {
            var context = GetContext(registration);
            _logger.LogInformation("Applying migrations for module schema '{Schema}'.", registration.Schema);
            await context.Database.MigrateAsync(cancellationToken);
        }
    }

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> GetPendingMigrationsAsync(
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        foreach (var registration in _registrations)
        {
            var context = GetContext(registration);
            var pending = await context.Database.GetPendingMigrationsAsync(cancellationToken);
            result[registration.Schema] = pending.ToList();
        }

        return result;
    }

    internal DbContext GetContext(ModuleDbContextRegistration registration) =>
        (DbContext)_serviceProvider.GetRequiredService(registration.ContextType);
}
