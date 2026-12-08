using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenFlowErp.Core.Persistence;

namespace OpenFlowErp.Infrastructure.Persistence;

public static class IdempotencyModelBuilderExtensions
{
    public static ModelBuilder ApplyIdempotencyConfiguration(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<IdempotencyRecord>(builder =>
        {
            builder.ToTable("idempotency_records");
            builder.HasKey(r => r.Id);

            builder.Property(r => r.IdempotencyKey).IsRequired().HasMaxLength(128);
            builder.Property(r => r.OperationScope).IsRequired().HasMaxLength(100);
            builder.Property(r => r.RequestFingerprint).IsRequired().HasMaxLength(64);
            builder.Property(r => r.Status).IsRequired();
            builder.Property(r => r.ResponseStatusCode);
            builder.Property(r => r.ResponsePayloadJson);
            builder.Property(r => r.LockedUntilUtc);
            builder.Property(r => r.CompletedAtUtc);
            builder.Property(r => r.ExpiresAtUtc).IsRequired();
            builder.Property(r => r.Version).IsRequired().IsConcurrencyToken();

            builder.HasIndex(r => new { r.OperationScope, r.IdempotencyKey }).IsUnique();
            builder.HasIndex(r => r.ExpiresAtUtc);
        });

        return modelBuilder;
    }
}

public sealed record IdempotencyExecutionResult<T>(
    T Response,
    int StatusCode,
    bool IsReplay);

public static class IdempotencyExecutor
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task<IdempotencyExecutionResult<TResponse>> ExecuteAsync<TResponse>(
        DbContext dbContext,
        string operationScope,
        string idempotencyKey,
        string requestFingerprint,
        TimeProvider timeProvider,
        Func<CancellationToken, Task<(TResponse Response, int StatusCode)>> action,
        TimeSpan? lockDuration = null,
        TimeSpan? retention = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(operationScope);
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(requestFingerprint);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(action);

        var normalizedKey = idempotencyKey.Trim();
        var normalizedScope = operationScope.Trim();
        var now = timeProvider.GetUtcNow();
        var lockUntil = now.Add(lockDuration ?? TimeSpan.FromSeconds(30));
        var expiresAt = now.Add(retention ?? TimeSpan.FromDays(7));

        var record = await TryAcquireRecordAsync(
            dbContext,
            normalizedScope,
            normalizedKey,
            requestFingerprint,
            now,
            lockUntil,
            expiresAt,
            cancellationToken);

        if (record.Status == IdempotencyStatus.Completed)
        {
            var replayed = JsonSerializer.Deserialize<TResponse>(record.ResponsePayloadJson!, JsonOptions)!;
            return new IdempotencyExecutionResult<TResponse>(
                replayed,
                record.ResponseStatusCode ?? 200,
                IsReplay: true);
        }

        var acquiredVersion = record.Version;

        try
        {
            var (response, statusCode) = await action(cancellationToken);
            var payloadJson = JsonSerializer.Serialize(response, JsonOptions);
            record.MarkCompleted(statusCode, payloadJson, timeProvider.GetUtcNow());
            await dbContext.SaveChangesAsync(cancellationToken);

            return new IdempotencyExecutionResult<TResponse>(response, statusCode, IsReplay: false);
        }
        catch
        {
            // Release lock only if this worker still owns the exact acquired Version (never delete a reclaimed lock).
            try
            {
                await dbContext.Set<IdempotencyRecord>()
                    .Where(r => r.Id == record.Id
                        && r.Status == IdempotencyStatus.Processing
                        && r.Version == acquiredVersion)
                    .ExecuteDeleteAsync(CancellationToken.None);
            }
            catch
            {
                // If an outer transaction rolled back, the Processing row is already gone.
            }

            throw;
        }
    }

    public static Task<int> PurgeExpiredAsync(
        DbContext dbContext,
        TimeProvider timeProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var now = timeProvider.GetUtcNow();
        return dbContext.Set<IdempotencyRecord>()
            .Where(r => r.ExpiresAtUtc <= now)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private static async Task<IdempotencyRecord> TryAcquireRecordAsync(
        DbContext dbContext,
        string scope,
        string key,
        string fingerprint,
        DateTimeOffset now,
        DateTimeOffset lockUntil,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        var newRecord = new IdempotencyRecord(key, scope, fingerprint, lockUntil, expiresAt);
        dbContext.Set<IdempotencyRecord>().Add(newRecord);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return newRecord;
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            dbContext.Entry(newRecord).State = EntityState.Detached;
        }

        var existing = await dbContext.Set<IdempotencyRecord>()
            .FirstOrDefaultAsync(r => r.OperationScope == scope && r.IdempotencyKey == key, cancellationToken)
            ?? throw new IdempotencyConflictException(
                $"Idempotency-Key '{key}' in scope '{scope}' is currently unavailable.",
                isInFlight: true);

        if (!string.Equals(existing.RequestFingerprint, fingerprint, StringComparison.Ordinal))
        {
            throw new IdempotencyConflictException(
                $"Idempotency-Key '{key}' was already used with a different request payload.");
        }

        if (existing.Status == IdempotencyStatus.Completed)
        {
            return existing;
        }

        if (existing.LockedUntilUtc.HasValue && existing.LockedUntilUtc.Value > now)
        {
            throw new IdempotencyConflictException(
                $"An operation with Idempotency-Key '{key}' is currently in progress.",
                isInFlight: true);
        }

        // Reclaim abandoned Processing record atomically (incrementing Version concurrency token).
        var previousLock = existing.LockedUntilUtc;
        var previousVersion = existing.Version;
        var reclaimed = await dbContext.Set<IdempotencyRecord>()
            .Where(r => r.Id == existing.Id
                && r.Status == IdempotencyStatus.Processing
                && r.LockedUntilUtc == previousLock
                && r.Version == previousVersion)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(r => r.LockedUntilUtc, lockUntil)
                    .SetProperty(r => r.Version, previousVersion + 1),
                cancellationToken);

        if (reclaimed == 0)
        {
            throw new IdempotencyConflictException(
                $"An operation with Idempotency-Key '{key}' was claimed by another worker.",
                isInFlight: true);
        }

        await dbContext.Entry(existing).ReloadAsync(cancellationToken);
        return existing;
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException switch
        {
            PostgresException pg => pg.SqlState == PostgresErrorCodes.UniqueViolation,
            SqliteException sq => sq.SqliteErrorCode == 19,
            _ => false
        };
}
