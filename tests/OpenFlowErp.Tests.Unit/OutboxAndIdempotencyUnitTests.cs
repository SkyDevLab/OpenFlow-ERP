using OpenFlowErp.Core.Events;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Outbox;
using OpenFlowErp.Infrastructure.Persistence;

namespace OpenFlowErp.Tests.Unit;

public sealed class OutboxAndIdempotencyUnitTests
{
    [Fact]
    public void OutboxMessage_TransitionsThroughProcessingRetryAndDeadLetter()
    {
        var now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        var msg = new OutboxMessage(Guid.NewGuid(), "TestEvent", "{\"id\":1}", now);

        Assert.Equal(OutboxMessageStatus.Pending, msg.Status);
        Assert.Equal(0, msg.AttemptCount);

        msg.MarkProcessing(now, now.AddSeconds(30));
        Assert.Equal(OutboxMessageStatus.Processing, msg.Status);
        Assert.Equal(1, msg.AttemptCount);

        msg.ScheduleRetry(now.AddSeconds(10), "transient error");
        Assert.Equal(OutboxMessageStatus.Pending, msg.Status);
        Assert.Equal(now.AddSeconds(10), msg.NextRetryAtUtc);
        Assert.Null(msg.LockedUntilUtc);

        msg.MarkProcessing(now.AddSeconds(10), now.AddSeconds(40));
        msg.MarkDeadLetter(new string('x', 3000));
        Assert.Equal(OutboxMessageStatus.DeadLetter, msg.Status);
        Assert.Equal(OutboxMessage.MaxErrorLength, msg.LastError!.Length);
    }

    [Fact]
    public void IdempotencyRecord_TracksLifecycleAndFingerprints()
    {
        var h1 = RequestFingerprintHasher.Compute("Invoice.Post", new { Id = 1, Amount = 100m });
        var h2 = RequestFingerprintHasher.Compute("Invoice.Post", new { Id = 1, Amount = 200m });
        Assert.NotEqual(h1, h2);

        var now = DateTimeOffset.UtcNow;
        var rec = new IdempotencyRecord("key-1", "Invoice.Post", h1, now.AddSeconds(30), now.AddDays(7));
        Assert.Equal(IdempotencyStatus.Processing, rec.Status);

        rec.MarkCompleted(201, "{\"ok\":true}", now);
        Assert.Equal(IdempotencyStatus.Completed, rec.Status);
        Assert.Equal(201, rec.ResponseStatusCode);
        Assert.Null(rec.LockedUntilUtc);
    }

    [Fact]
    public async Task TransientRetryPolicy_RetriesTransientOnly_AndRespectsCancellation()
    {
        var attempts = 0;
        var result = await TransientRetryPolicy.ExecuteAsync(
            _ =>
            {
                attempts++;
                if (attempts < 3)
                {
                    throw new TimeoutException("transient");
                }

                return Task.FromResult(42);
            },
            maxAttempts: 4,
            baseDelay: TimeSpan.FromMilliseconds(1));

        Assert.Equal(3, attempts);
        Assert.Equal(42, result);

        var nonTransientAttempts = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            TransientRetryPolicy.ExecuteAsync<int>(
                _ =>
                {
                    nonTransientAttempts++;
                    throw new InvalidOperationException("validation failure");
                },
                maxAttempts: 4,
                baseDelay: TimeSpan.FromMilliseconds(1)));
        Assert.Equal(1, nonTransientAttempts);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            TransientRetryPolicy.ExecuteAsync(
                _ => Task.FromResult(1),
                cancellationToken: cts.Token));
    }
}
