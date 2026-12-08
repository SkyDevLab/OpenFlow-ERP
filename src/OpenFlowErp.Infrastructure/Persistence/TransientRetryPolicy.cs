using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace OpenFlowErp.Infrastructure.Persistence;

/// <summary>
/// Bounded exponential-backoff retry helper for transient database/concurrency failures.
/// Do not wrap an inner call that already runs inside an active <see cref="Core.Persistence.IModuleTransactionCoordinator"/> transaction;
/// the outer transaction owner owns retry.
/// </summary>
public static class TransientRetryPolicy
{
    public static async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> action,
        TimeProvider? timeProvider = null,
        int maxAttempts = 4,
        TimeSpan? baseDelay = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (maxAttempts < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxAttempts), "MaxAttempts must be at least 1.");
        }

        var provider = timeProvider ?? TimeProvider.System;
        var initialDelay = baseDelay ?? TimeSpan.FromMilliseconds(25);

        for (var attempt = 1; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                return await action(cancellationToken);
            }
            catch (Exception ex) when (
                ex is not OperationCanceledException
                && attempt < maxAttempts
                && IsTransient(ex))
            {
                var exponentialMs = initialDelay.TotalMilliseconds * Math.Pow(2, attempt - 1);
                var jitterMs = Random.Shared.NextDouble() * Math.Min(50.0, exponentialMs * 0.25);
                var delay = TimeSpan.FromMilliseconds(exponentialMs + jitterMs);
                await Task.Delay(delay, provider, cancellationToken);
            }
        }
    }

    public static bool IsTransient(Exception exception)
    {
        if (exception is DbUpdateConcurrencyException or TimeoutException)
        {
            return true;
        }

        if (exception is DbUpdateException dbEx && dbEx.InnerException is not null)
        {
            return IsTransient(dbEx.InnerException);
        }

        if (exception is PostgresException pg)
        {
            return pg.SqlState is PostgresErrorCodes.SerializationFailure
                or PostgresErrorCodes.DeadlockDetected
                or PostgresErrorCodes.LockNotAvailable
                or PostgresErrorCodes.TooManyConnections
                or PostgresErrorCodes.CannotConnectNow
                or PostgresErrorCodes.ConnectionException;
        }

        if (exception is NpgsqlException npgsql)
        {
            return npgsql.IsTransient;
        }

        return false;
    }
}
