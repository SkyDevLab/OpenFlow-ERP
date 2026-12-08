using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Core.Events;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Outbox;
using OpenFlowErp.Infrastructure.Persistence;

namespace OpenFlowErp.Tests.Integration.Postgres;

public sealed class PostgresOutboxAndIdempotencyTests : IClassFixture<PostgresDatabaseFixture>, IAsyncLifetime
{
    private readonly PostgresDatabaseFixture _fixture;
    private ServiceProvider? _services;
    private TestEventTracker _tracker = new();

    public PostgresOutboxAndIdempotencyTests(PostgresDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        if (string.IsNullOrEmpty(_fixture.ConnectionString))
        {
            return;
        }

        _tracker = new TestEventTracker();

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "PostgreSQL",
                ["Database:ConnectionString"] = _fixture.ConnectionString,
                ["Outbox:Enabled"] = "false",
                ["Outbox:MaxAttempts"] = "3",
                ["Outbox:BaseRetryDelaySeconds"] = "1"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(_tracker);
        services.AddDatabaseInfrastructure(configuration);
        services.AddOutboxInfrastructure(configuration);
        services.AddPostgresModuleDbContext<OutboxTestDbContext, PostgresOutboxTestDbContext>(
            configuration,
            OutboxTestDbContext.SchemaName);
        services.AddModuleOutbox<OutboxTestDbContext>(OutboxTestDbContext.SchemaName);
        services.AddIntegrationEventHandler<TestSampleEvent, TestSampleEventHandler>();

        _services = services.BuildServiceProvider();

        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OutboxTestDbContext>();
        await db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task Outbox_RollsBackWithBusinessChanges_AndPersistsAfterCommit()
    {
        var rolledBackEventId = Guid.NewGuid();
        var committedEventId = Guid.NewGuid();

        await using (var scope = _services!.CreateAsyncScope())
        {
            var coordinator = scope.ServiceProvider.GetRequiredService<IModuleTransactionCoordinator>();
            var db = scope.ServiceProvider.GetRequiredService<OutboxTestDbContext>();

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                coordinator.ExecuteInTransactionAsync(async ct =>
                {
                    db.Set<OutboxMessage>().Add(OutboxServiceCollectionExtensions.CreateOutboxMessage(
                        new TestSampleEvent(rolledBackEventId, DateTimeOffset.UtcNow, "Rollback", false)));
                    await db.SaveChangesAsync(ct);
                    throw new InvalidOperationException("Abort");
                }));

            await coordinator.ExecuteInTransactionAsync(async ct =>
            {
                db.Set<OutboxMessage>().Add(OutboxServiceCollectionExtensions.CreateOutboxMessage(
                    new TestSampleEvent(committedEventId, DateTimeOffset.UtcNow, "Commit", false)));
                await db.SaveChangesAsync(ct);
            });
        }

        await using (var verifyScope = _services!.CreateAsyncScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<OutboxTestDbContext>();
            Assert.False(await db.Set<OutboxMessage>().AnyAsync(m => m.EventId == rolledBackEventId));
            Assert.True(await db.Set<OutboxMessage>().AnyAsync(m => m.EventId == committedEventId));
        }

        var dispatcher = _services!.GetRequiredService<OutboxDispatcher>();
        await dispatcher.ProcessBatchAsync();

        Assert.Contains(committedEventId, _tracker.HandledEventIds);
        Assert.DoesNotContain(rolledBackEventId, _tracker.HandledEventIds);
    }

    [PostgresFact]
    public async Task Outbox_ConcurrentDispatchers_ClaimEachEventOnceViaSkipLocked()
    {
        var eventIds = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToList();

        await using (var scope = _services!.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OutboxTestDbContext>();
            foreach (var id in eventIds)
            {
                db.Set<OutboxMessage>().Add(OutboxServiceCollectionExtensions.CreateOutboxMessage(
                    new TestSampleEvent(id, DateTimeOffset.UtcNow, "Concurrent", false)));
            }

            await db.SaveChangesAsync();
        }

        var dispatcher = _services!.GetRequiredService<OutboxDispatcher>();
        await Task.WhenAll(dispatcher.ProcessBatchAsync(), dispatcher.ProcessBatchAsync());

        foreach (var id in eventIds)
        {
            Assert.Equal(1, _tracker.HandledEventIds.Count(x => x == id));
        }
    }

    [PostgresFact]
    public async Task Outbox_ReclaimsAbandonedProcessingRecord_AndMovesExhaustedRetriesToDeadLetter()
    {
        var abandonedId = Guid.NewGuid();
        var failingId = Guid.NewGuid();

        await using (var scope = _services!.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OutboxTestDbContext>();

            var abandoned = OutboxServiceCollectionExtensions.CreateOutboxMessage(
                new TestSampleEvent(abandonedId, DateTimeOffset.UtcNow, "Abandoned", false));
            abandoned.MarkProcessing(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(-1));
            db.Set<OutboxMessage>().Add(abandoned);

            var failing = OutboxServiceCollectionExtensions.CreateOutboxMessage(
                new TestSampleEvent(failingId, DateTimeOffset.UtcNow, "AlwaysFail", true));
            db.Set<OutboxMessage>().Add(failing);

            await db.SaveChangesAsync();
        }

        var dispatcher = _services!.GetRequiredService<OutboxDispatcher>();
        await dispatcher.ProcessBatchAsync();

        Assert.Contains(abandonedId, _tracker.HandledEventIds);

        await using var verifyScope = _services!.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<OutboxTestDbContext>();

        var abandonedRow = await verifyDb.Set<OutboxMessage>().SingleAsync(m => m.EventId == abandonedId);
        Assert.Equal(OutboxMessageStatus.Processed, abandonedRow.Status);

        var failingRow = await verifyDb.Set<OutboxMessage>().SingleAsync(m => m.EventId == failingId);
        Assert.Equal(OutboxMessageStatus.Pending, failingRow.Status);
        Assert.Equal(1, failingRow.AttemptCount);
        Assert.NotNull(failingRow.NextRetryAtUtc);

        // Simulate exhaustion by forcing attempts to MaxAttempts - 1 and clearing NextRetryAtUtc.
        failingRow.MarkProcessing(DateTimeOffset.UtcNow.AddMinutes(-2), DateTimeOffset.UtcNow.AddMinutes(-1));
        failingRow.ScheduleRetry(DateTimeOffset.UtcNow.AddSeconds(-1), "retry");
        await verifyDb.SaveChangesAsync();

        await dispatcher.ProcessBatchAsync();
        await verifyDb.Entry(failingRow).ReloadAsync();
        Assert.Equal(OutboxMessageStatus.DeadLetter, failingRow.Status);
    }

    [PostgresFact]
    public async Task Outbox_DuplicateDelivery_IsDeduplicatedByIdempotentConsumer()
    {
        var eventId = Guid.NewGuid();
        var executionCount = 0;

        await using var scope = _services!.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OutboxTestDbContext>();

        var first = await IdempotentEventConsumer.TryConsumeAsync(
            db,
            eventId,
            "TestConsumer",
            TimeProvider.System,
            _ =>
            {
                executionCount++;
                return Task.CompletedTask;
            });

        var duplicate = await IdempotentEventConsumer.TryConsumeAsync(
            db,
            eventId,
            "TestConsumer",
            TimeProvider.System,
            _ =>
            {
                executionCount++;
                return Task.CompletedTask;
            });

        Assert.True(first);
        Assert.False(duplicate);
        Assert.Equal(1, executionCount);
    }

    [PostgresFact]
    public async Task Idempotency_EnforcesFingerprintConflict_ConcurrentReplay_AndRetention()
    {
        var key = $"idem-{Guid.NewGuid():N}";
        var fp1 = RequestFingerprintHasher.Compute("Test.Op", new { Value = 1 });
        var fp2 = RequestFingerprintHasher.Compute("Test.Op", new { Value = 2 });
        var execCount = 0;

        await using (var scope1 = _services!.CreateAsyncScope())
        {
            var db1 = scope1.ServiceProvider.GetRequiredService<OutboxTestDbContext>();
            var r1 = await IdempotencyExecutor.ExecuteAsync(
                db1,
                "Test.Op",
                key,
                fp1,
                TimeProvider.System,
                _ =>
                {
                    Interlocked.Increment(ref execCount);
                    return Task.FromResult((new { Done = true }, 201));
                });

            Assert.False(r1.IsReplay);
            Assert.Equal(201, r1.StatusCode);
        }

        // Replay with same key & same fingerprint
        await using (var scope2 = _services!.CreateAsyncScope())
        {
            var db2 = scope2.ServiceProvider.GetRequiredService<OutboxTestDbContext>();
            var r2 = await IdempotencyExecutor.ExecuteAsync<dynamic>(
                db2,
                "Test.Op",
                key,
                fp1,
                TimeProvider.System,
                _ =>
                {
                    Interlocked.Increment(ref execCount);
                    return Task.FromResult(((dynamic)new { Done = true }, 201));
                });

            Assert.True(r2.IsReplay);
            Assert.Equal(1, execCount);

            await Assert.ThrowsAsync<IdempotencyConflictException>(() =>
                IdempotencyExecutor.ExecuteAsync(
                    db2,
                    "Test.Op",
                    key,
                    fp2,
                    TimeProvider.System,
                    _ => Task.FromResult((new { Done = true }, 201))));
        }

        // Concurrent requests with a brand new key
        var concurrentKey = $"conc-{Guid.NewGuid():N}";
        var concurrentCount = 0;
        var tasks = Enumerable.Range(0, 4).Select(async _ =>
        {
            await using var s = _services!.CreateAsyncScope();
            var db = s.ServiceProvider.GetRequiredService<OutboxTestDbContext>();
            try
            {
                return await IdempotencyExecutor.ExecuteAsync(
                    db,
                    "Test.Op",
                    concurrentKey,
                    fp1,
                    TimeProvider.System,
                    async ct =>
                    {
                        Interlocked.Increment(ref concurrentCount);
                        await Task.Delay(50, ct);
                        return ("ok", 200);
                    });
            }
            catch (IdempotencyConflictException ex) when (ex.IsInFlight)
            {
                return null;
            }
        });

        var results = await Task.WhenAll(tasks);
        Assert.Equal(1, concurrentCount);
        Assert.Contains(results, r => r is { IsReplay: false });

        // Expired processing lock: concurrent recovery attempts allow only 1 winner.
        var expiredKey = $"exp-{Guid.NewGuid():N}";
        await using (var seedScope = _services!.CreateAsyncScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<OutboxTestDbContext>();
            var stale = new IdempotencyRecord(
                expiredKey,
                "Test.Op",
                fp1,
                DateTimeOffset.UtcNow.AddMinutes(-2),
                DateTimeOffset.UtcNow.AddDays(1));
            seedDb.Set<IdempotencyRecord>().Add(stale);
            await seedDb.SaveChangesAsync();
        }

        var recoveryCount = 0;
        var recoveryTasks = Enumerable.Range(0, 4).Select(async _ =>
        {
            await using var s = _services!.CreateAsyncScope();
            var db = s.ServiceProvider.GetRequiredService<OutboxTestDbContext>();
            try
            {
                return await IdempotencyExecutor.ExecuteAsync(
                    db,
                    "Test.Op",
                    expiredKey,
                    fp1,
                    TimeProvider.System,
                    async ct =>
                    {
                        Interlocked.Increment(ref recoveryCount);
                        await Task.Delay(50, ct);
                        return ("recovered", 200);
                    });
            }
            catch (IdempotencyConflictException ex) when (ex.IsInFlight)
            {
                return null;
            }
        });

        var recoveryResults = await Task.WhenAll(recoveryTasks);
        Assert.Equal(1, recoveryCount);
        Assert.Single(recoveryResults, r => r is { IsReplay: false });
    }

    [PostgresFact]
    public async Task Idempotency_StaleWorkerConcurrencyFailure_DoesNotDeleteReclaimedWorker2Lock()
    {
        var fp = RequestFingerprintHasher.Compute("Test.StaleRecovery", new { Id = 99 });

        for (var round = 0; round < 3; round++)
        {
            var key = $"stale-race-{round}-{Guid.NewGuid():N}";
            var worker1Acquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var worker1CanFinish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var worker2Acquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var worker2CanFinish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            // 1. Worker 1 acquires lock with short 150ms lease.
            var worker1Task = Task.Run(async () =>
            {
                await using var s1 = _services!.CreateAsyncScope();
                var db1 = s1.ServiceProvider.GetRequiredService<OutboxTestDbContext>();
                return await IdempotencyExecutor.ExecuteAsync(
                    db1,
                    "Test.StaleRecovery",
                    key,
                    fp,
                    TimeProvider.System,
                    async _ =>
                    {
                        worker1Acquired.TrySetResult();
                        await worker1CanFinish.Task;
                        return ("worker1-result", 200);
                    },
                    lockDuration: TimeSpan.FromMilliseconds(150));
            });

            await worker1Acquired.Task;

            // 2. Wait until Worker 1's lock expires.
            await Task.Delay(250);

            // 3. Worker 2 reclaims the expired lock and holds it active.
            var worker2Task = Task.Run(async () =>
            {
                await using var s2 = _services!.CreateAsyncScope();
                var db2 = s2.ServiceProvider.GetRequiredService<OutboxTestDbContext>();
                return await IdempotencyExecutor.ExecuteAsync(
                    db2,
                    "Test.StaleRecovery",
                    key,
                    fp,
                    TimeProvider.System,
                    async _ =>
                    {
                        worker2Acquired.TrySetResult();
                        await worker2CanFinish.Task;
                        return ("worker2-result", 201);
                    },
                    lockDuration: TimeSpan.FromSeconds(10));
            });

            await worker2Acquired.Task;

            // 4. Worker 1 attempts completion and hits DbUpdateConcurrencyException.
            worker1CanFinish.TrySetResult();
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => worker1Task);

            // 5. Worker 1's cleanup must NOT have deleted Worker 2's active Processing lock.
            await using (var checkScope = _services!.CreateAsyncScope())
            {
                var checkDb = checkScope.ServiceProvider.GetRequiredService<OutboxTestDbContext>();
                var activeLock = await checkDb.Set<IdempotencyRecord>()
                    .AsNoTracking()
                    .SingleOrDefaultAsync(r => r.OperationScope == "Test.StaleRecovery" && r.IdempotencyKey == key);
                Assert.NotNull(activeLock);
                Assert.Equal(IdempotencyStatus.Processing, activeLock!.Status);
            }

            // 6. Worker 2 completes successfully.
            worker2CanFinish.TrySetResult();
            var w2Result = await worker2Task;
            Assert.False(w2Result.IsReplay);
            Assert.Equal("worker2-result", w2Result.Response);
            Assert.Equal(201, w2Result.StatusCode);

            // 7. Subsequent request replays Worker 2's stored result.
            await using var replayScope = _services!.CreateAsyncScope();
            var replayDb = replayScope.ServiceProvider.GetRequiredService<OutboxTestDbContext>();
            var replay = await IdempotencyExecutor.ExecuteAsync(
                replayDb,
                "Test.StaleRecovery",
                key,
                fp,
                TimeProvider.System,
                _ => Task.FromResult(("should-not-run", 500)));

            Assert.True(replay.IsReplay);
            Assert.Equal("worker2-result", replay.Response);
            Assert.Equal(201, replay.StatusCode);
        }
    }

    public sealed record TestSampleEvent(
        Guid EventId,
        DateTimeOffset OccurredAtUtc,
        string Label,
        bool ShouldFail) : IIntegrationEvent
    {
        public string EventType => typeof(TestSampleEvent).FullName!;
    }

    private sealed class TestEventTracker
    {
        public List<Guid> HandledEventIds { get; } = [];
    }

    private sealed class TestSampleEventHandler : IIntegrationEventHandler<TestSampleEvent>
    {
        private readonly TestEventTracker _tracker;

        public TestSampleEventHandler(TestEventTracker tracker)
        {
            _tracker = tracker;
        }

        public Task HandleAsync(TestSampleEvent integrationEvent, CancellationToken cancellationToken = default)
        {
            if (integrationEvent.ShouldFail)
            {
                throw new InvalidOperationException("Simulated handler failure.");
            }

            lock (_tracker.HandledEventIds)
            {
                _tracker.HandledEventIds.Add(integrationEvent.EventId);
            }

            return Task.CompletedTask;
        }
    }

    internal abstract class OutboxTestDbContext : ModuleDbContext
    {
        public const string SchemaName = "outbox_test";

        protected OutboxTestDbContext(DbContextOptions options)
            : base(options)
        {
        }

        public override string Schema => SchemaName;

        protected override void ConfigureModel(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyOutboxConfiguration();
            modelBuilder.ApplyIdempotencyConfiguration();
        }
    }

    internal sealed class PostgresOutboxTestDbContext : OutboxTestDbContext
    {
        public PostgresOutboxTestDbContext(DbContextOptions<PostgresOutboxTestDbContext> options)
            : base(options)
        {
        }
    }
}
