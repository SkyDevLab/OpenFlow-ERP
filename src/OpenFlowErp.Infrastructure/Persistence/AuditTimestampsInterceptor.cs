using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Infrastructure.Persistence;

/// <summary>
/// Maintains <see cref="EntityBase"/> audit timestamps for both synchronous and asynchronous SaveChanges.
/// </summary>
/// <remarks>
/// Inserts: <c>CreatedAtUtc</c> is set to now unless already assigned (normalized to UTC).
/// Updates: <c>CreatedAtUtc</c> is restored and excluded from the UPDATE; <c>UpdatedAtUtc</c> is set to now.
/// Bulk operations (<c>ExecuteUpdate</c>/<c>ExecuteDelete</c>) bypass the change tracker and therefore this interceptor.
/// </remarks>
public sealed class AuditTimestampsInterceptor : SaveChangesInterceptor
{
    private readonly TimeProvider _timeProvider;

    public AuditTimestampsInterceptor(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        ApplyTimestamps(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ApplyTimestamps(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void ApplyTimestamps(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var now = _timeProvider.GetUtcNow();

        foreach (var entry in context.ChangeTracker.Entries<EntityBase>())
        {
            var createdAt = entry.Property(e => e.CreatedAtUtc);
            var updatedAt = entry.Property(e => e.UpdatedAtUtc);

            switch (entry.State)
            {
                case EntityState.Added:
                    createdAt.CurrentValue = createdAt.CurrentValue == default
                        ? now
                        : createdAt.CurrentValue.ToUniversalTime();
                    updatedAt.CurrentValue = updatedAt.CurrentValue?.ToUniversalTime();
                    break;

                case EntityState.Modified:
                    createdAt.CurrentValue = createdAt.OriginalValue;
                    createdAt.IsModified = false;
                    updatedAt.CurrentValue = now;
                    break;
            }
        }
    }
}
