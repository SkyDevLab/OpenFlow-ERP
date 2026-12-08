using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Core.Events;

public enum OutboxMessageStatus
{
    Pending = 0,
    Processing = 1,
    Processed = 2,
    DeadLetter = 3
}

public sealed class OutboxMessage : EntityBase
{
    public const int MaxErrorLength = 2000;

    private OutboxMessage()
    {
    }

    public OutboxMessage(
        Guid eventId,
        string eventType,
        string payloadJson,
        DateTimeOffset occurredAtUtc)
    {
        if (eventId == Guid.Empty)
        {
            throw new ArgumentException("EventId must not be empty.", nameof(eventId));
        }

        if (string.IsNullOrWhiteSpace(eventType))
        {
            throw new ArgumentException("EventType is required.", nameof(eventType));
        }

        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            throw new ArgumentException("PayloadJson is required.", nameof(payloadJson));
        }

        EventId = eventId;
        EventType = eventType.Trim();
        PayloadJson = payloadJson;
        OccurredAtUtc = occurredAtUtc.ToUniversalTime();
        Status = OutboxMessageStatus.Pending;
        AttemptCount = 0;
    }

    public Guid EventId { get; private set; }

    public string EventType { get; private set; } = string.Empty;

    public string PayloadJson { get; private set; } = string.Empty;

    public OutboxMessageStatus Status { get; private set; }

    public int AttemptCount { get; private set; }

    public DateTimeOffset? LastAttemptedAtUtc { get; private set; }

    public DateTimeOffset? NextRetryAtUtc { get; private set; }

    public DateTimeOffset? LockedUntilUtc { get; private set; }

    public DateTimeOffset? ProcessedAtUtc { get; private set; }

    public string? LastError { get; private set; }

    public DateTimeOffset OccurredAtUtc { get; private set; }

    public void MarkProcessing(DateTimeOffset nowUtc, DateTimeOffset lockedUntilUtc)
    {
        Status = OutboxMessageStatus.Processing;
        AttemptCount++;
        LastAttemptedAtUtc = nowUtc;
        LockedUntilUtc = lockedUntilUtc;
    }

    public void MarkProcessed(DateTimeOffset nowUtc)
    {
        Status = OutboxMessageStatus.Processed;
        ProcessedAtUtc = nowUtc;
        LockedUntilUtc = null;
        NextRetryAtUtc = null;
        LastError = null;
    }

    public void ScheduleRetry(DateTimeOffset nextRetryAtUtc, string error)
    {
        Status = OutboxMessageStatus.Pending;
        NextRetryAtUtc = nextRetryAtUtc;
        LockedUntilUtc = null;
        LastError = TruncateError(error);
    }

    public void MarkDeadLetter(string error)
    {
        Status = OutboxMessageStatus.DeadLetter;
        LockedUntilUtc = null;
        NextRetryAtUtc = null;
        LastError = TruncateError(error);
    }

    private static string TruncateError(string error)
    {
        if (string.IsNullOrWhiteSpace(error))
        {
            return "Unknown outbox processing error.";
        }

        var trimmed = error.Trim();
        return trimmed.Length <= MaxErrorLength ? trimmed : trimmed[..MaxErrorLength];
    }
}

public sealed class OutboxConsumedEvent : EntityBase
{
    private OutboxConsumedEvent()
    {
    }

    public OutboxConsumedEvent(Guid eventId, string consumerName, DateTimeOffset consumedAtUtc)
    {
        if (eventId == Guid.Empty)
        {
            throw new ArgumentException("EventId must not be empty.", nameof(eventId));
        }

        if (string.IsNullOrWhiteSpace(consumerName))
        {
            throw new ArgumentException("ConsumerName is required.", nameof(consumerName));
        }

        EventId = eventId;
        ConsumerName = consumerName.Trim();
        ConsumedAtUtc = consumedAtUtc.ToUniversalTime();
    }

    public Guid EventId { get; private set; }

    public string ConsumerName { get; private set; } = string.Empty;

    public DateTimeOffset ConsumedAtUtc { get; private set; }
}
