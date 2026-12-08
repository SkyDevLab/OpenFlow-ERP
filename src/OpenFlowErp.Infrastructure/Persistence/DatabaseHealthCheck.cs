using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace OpenFlowErp.Infrastructure.Persistence;

/// <summary>
/// Readiness check: verifies connectivity and that no migrations are pending for every module DbContext.
/// Descriptions never include exception details or connection information.
/// </summary>
public sealed class DatabaseHealthCheck : IHealthCheck
{
    private readonly ModuleDatabaseMigrator _migrator;
    private readonly IEnumerable<ModuleDbContextRegistration> _registrations;

    public DatabaseHealthCheck(
        ModuleDatabaseMigrator migrator,
        IEnumerable<ModuleDbContextRegistration> registrations)
    {
        _migrator = migrator;
        _registrations = registrations;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var problems = new List<string>();

        foreach (var registration in _registrations)
        {
            try
            {
                var dbContext = _migrator.GetContext(registration);

                if (!await dbContext.Database.CanConnectAsync(cancellationToken))
                {
                    problems.Add($"Module '{registration.Schema}': database connection failed.");
                    continue;
                }

                var pending = (await dbContext.Database.GetPendingMigrationsAsync(cancellationToken)).Count();
                if (pending > 0)
                {
                    problems.Add($"Module '{registration.Schema}': {pending} pending migration(s).");
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                problems.Add($"Module '{registration.Schema}': database check failed.");
            }
        }

        return problems.Count == 0
            ? HealthCheckResult.Healthy("All module databases are reachable and fully migrated.")
            : HealthCheckResult.Unhealthy(string.Join(" ", problems));
    }
}
