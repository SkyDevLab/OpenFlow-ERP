using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenFlowErp.Core.Events;
using OpenFlowErp.Infrastructure.Persistence;

namespace OpenFlowErp.Infrastructure.Outbox;

/// <summary>
/// Ensures at-least-once outbox event consumers execute idempotently using a unique (EventId, ConsumerName) constraint.
/// </summary>
public static class IdempotentEventConsumer
{
    public static async Task<bool> TryConsumeAsync(
        ModuleDbContext dbContext,
        Guid eventId,
        string consumerName,
        TimeProvider timeProvider,
        Func<CancellationToken, Task> handleAsync,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(consumerName);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(handleAsync);

        var normalizedConsumer = consumerName.Trim();

        var alreadyConsumed = await dbContext.Set<OutboxConsumedEvent>()
            .AsNoTracking()
            .AnyAsync(e => e.EventId == eventId && e.ConsumerName == normalizedConsumer, cancellationToken);

        if (alreadyConsumed)
        {
            return false;
        }

        var consumed = new OutboxConsumedEvent(eventId, normalizedConsumer, timeProvider.GetUtcNow());
        dbContext.Set<OutboxConsumedEvent>().Add(consumed);

        try
        {
            await handleAsync(cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            dbContext.Entry(consumed).State = EntityState.Detached;
            return false;
        }
    }
}
