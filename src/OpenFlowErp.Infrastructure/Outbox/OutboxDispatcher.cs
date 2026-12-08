using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using OpenFlowErp.Core.Events;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;

namespace OpenFlowErp.Infrastructure.Outbox;

public sealed class OutboxDispatcher : BackgroundService
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEnumerable<OutboxSchemaRegistration> _schemas;
    private readonly IReadOnlyDictionary<string, Type> _eventTypes;
    private readonly IOptions<OutboxOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<OutboxDispatcher> _logger;

    public OutboxDispatcher(
        IServiceScopeFactory scopeFactory,
        IEnumerable<OutboxSchemaRegistration> schemas,
        IEnumerable<OutboxEventTypeRegistration> eventTypes,
        IOptions<OutboxOptions> options,
        TimeProvider timeProvider,
        ILogger<OutboxDispatcher> logger)
    {
        _scopeFactory = scopeFactory;
        _schemas = schemas;
        _eventTypes = eventTypes.ToDictionary(e => e.EventType, e => e.ClrType, StringComparer.Ordinal);
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var opts = _options.Value;
            if (opts.Enabled)
            {
                try
                {
                    await ProcessBatchAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Unhandled error in OutboxDispatcher polling loop.");
                }
            }

            var interval = TimeSpan.FromSeconds(Math.Max(1, opts.PollingIntervalSeconds));
            await Task.Delay(interval, _timeProvider, stoppingToken);
        }
    }

    public async Task<int> ProcessBatchAsync(CancellationToken cancellationToken = default)
    {
        var totalProcessed = 0;

        foreach (var schemaRegistration in _schemas)
        {
            cancellationToken.ThrowIfCancellationRequested();
            totalProcessed += await ProcessSchemaBatchAsync(schemaRegistration, cancellationToken);
        }

        return totalProcessed;
    }

    public async Task<int> PurgeProcessedAsync(
        OutboxSchemaRegistration schemaRegistration,
        CancellationToken cancellationToken = default)
    {
        var retentionDays = Math.Max(1, _options.Value.ProcessedRetentionDays);
        var cutoff = _timeProvider.GetUtcNow().AddDays(-retentionDays);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var dbContext = (ModuleDbContext)scope.ServiceProvider.GetRequiredService(schemaRegistration.ContextType);
        if (dbContext.Provider != DatabaseProvider.PostgreSQL)
        {
            return 0;
        }

        return await dbContext.Set<OutboxMessage>()
            .Where(m => m.Status == OutboxMessageStatus.Processed && m.ProcessedAtUtc <= cutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private async Task<int> ProcessSchemaBatchAsync(
        OutboxSchemaRegistration schemaRegistration,
        CancellationToken cancellationToken)
    {
        var claimed = await ClaimBatchAsync(schemaRegistration, cancellationToken);
        if (claimed.Count == 0)
        {
            return 0;
        }

        foreach (var item in claimed)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                // Dispatch outside any database transaction or row lock.
                await DispatchSingleEventAsync(item, cancellationToken);
                await MarkProcessedAsync(schemaRegistration, item.Id, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Failed to dispatch outbox event {EventId} ({EventType}) on attempt {Attempt}.",
                    item.EventId,
                    item.EventType,
                    item.AttemptCount);

                await MarkFailedAsync(schemaRegistration, item.Id, item.AttemptCount, ex.Message, cancellationToken);
            }
        }

        return claimed.Count;
    }

    private async Task<List<ClaimedOutboxItem>> ClaimBatchAsync(
        OutboxSchemaRegistration schemaRegistration,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var dbContext = (ModuleDbContext)scope.ServiceProvider.GetRequiredService(schemaRegistration.ContextType);
        if (dbContext.Provider != DatabaseProvider.PostgreSQL)
        {
            return [];
        }

        var opts = _options.Value;
        var now = _timeProvider.GetUtcNow();
        var lockUntil = now.AddSeconds(Math.Max(5, opts.LockDurationSeconds));
        var batchSize = Math.Clamp(opts.BatchSize, 1, 500);

        await using var tx = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var connection = dbContext.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        var claimed = new List<ClaimedOutboxItem>();
        await using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = tx.GetDbTransaction();
            cmd.CommandText = $"""
                WITH claimed AS (
                    SELECT "Id"
                    FROM "{schemaRegistration.Schema}".outbox_messages
                    WHERE ("Status" = 0 AND ("NextRetryAtUtc" IS NULL OR "NextRetryAtUtc" <= @now))
                       OR ("Status" = 1 AND "LockedUntilUtc" <= @now)
                    ORDER BY "OccurredAtUtc", "CreatedAtUtc"
                    LIMIT @batchSize
                    FOR UPDATE SKIP LOCKED
                )
                UPDATE "{schemaRegistration.Schema}".outbox_messages AS m
                SET "Status" = 1,
                    "AttemptCount" = m."AttemptCount" + 1,
                    "LastAttemptedAtUtc" = @now,
                    "LockedUntilUtc" = @lockUntil,
                    "UpdatedAtUtc" = @now
                FROM claimed
                WHERE m."Id" = claimed."Id"
                RETURNING m."Id", m."EventId", m."EventType", m."PayloadJson", m."AttemptCount";
                """;

            cmd.Parameters.Add(new NpgsqlParameter("@now", now));
            cmd.Parameters.Add(new NpgsqlParameter("@lockUntil", lockUntil));
            cmd.Parameters.Add(new NpgsqlParameter("@batchSize", batchSize));

            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                claimed.Add(new ClaimedOutboxItem(
                    reader.GetGuid(0),
                    reader.GetGuid(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetInt32(4)));
            }
        }

        await tx.CommitAsync(cancellationToken);
        return claimed;
    }

    private async Task DispatchSingleEventAsync(ClaimedOutboxItem item, CancellationToken cancellationToken)
    {
        if (!_eventTypes.TryGetValue(item.EventType, out var clrType))
        {
            throw new InvalidOperationException($"No integration event CLR type registered for '{item.EventType}'.");
        }

        var integrationEvent = JsonSerializer.Deserialize(item.PayloadJson, clrType, SerializerOptions)
            ?? throw new InvalidOperationException($"Failed to deserialize outbox event '{item.EventType}'.");

        await using var scope = _scopeFactory.CreateAsyncScope();
        var handlerInterface = typeof(IIntegrationEventHandler<>).MakeGenericType(clrType);
        var handlers = scope.ServiceProvider.GetServices(handlerInterface).ToList();

        if (handlers.Count == 0)
        {
            return;
        }

        var handleMethod = handlerInterface.GetMethod(nameof(IIntegrationEventHandler<IIntegrationEvent>.HandleAsync))!;
        foreach (var handler in handlers)
        {
            var task = (Task)handleMethod.Invoke(handler, [integrationEvent, cancellationToken])!;
            await task;
        }
    }

    private async Task MarkProcessedAsync(
        OutboxSchemaRegistration schemaRegistration,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var dbContext = (ModuleDbContext)scope.ServiceProvider.GetRequiredService(schemaRegistration.ContextType);
        var message = await dbContext.Set<OutboxMessage>().FirstOrDefaultAsync(m => m.Id == messageId, cancellationToken);
        if (message is null)
        {
            return;
        }

        message.MarkProcessed(_timeProvider.GetUtcNow());
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task MarkFailedAsync(
        OutboxSchemaRegistration schemaRegistration,
        Guid messageId,
        int attemptCount,
        string error,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var dbContext = (ModuleDbContext)scope.ServiceProvider.GetRequiredService(schemaRegistration.ContextType);
        var message = await dbContext.Set<OutboxMessage>().FirstOrDefaultAsync(m => m.Id == messageId, cancellationToken);
        if (message is null)
        {
            return;
        }

        var opts = _options.Value;
        var maxAttempts = Math.Max(1, opts.MaxAttempts);
        if (attemptCount >= maxAttempts)
        {
            message.MarkDeadLetter(error);
        }
        else
        {
            var delay = ComputeBackoffDelay(attemptCount, opts);
            message.ScheduleRetry(_timeProvider.GetUtcNow().Add(delay), error);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    internal static TimeSpan ComputeBackoffDelay(int attemptCount, OutboxOptions opts)
    {
        var baseSeconds = Math.Max(1, opts.BaseRetryDelaySeconds);
        var maxSeconds = Math.Max(baseSeconds, opts.MaxRetryDelaySeconds);
        var exponential = baseSeconds * Math.Pow(2, Math.Max(0, attemptCount - 1));
        var capped = Math.Min(maxSeconds, exponential);
        var jitter = Random.Shared.NextDouble() * Math.Min(2.0, capped * 0.25);
        return TimeSpan.FromSeconds(capped + jitter);
    }

    private sealed record ClaimedOutboxItem(
        Guid Id,
        Guid EventId,
        string EventType,
        string PayloadJson,
        int AttemptCount);
}
