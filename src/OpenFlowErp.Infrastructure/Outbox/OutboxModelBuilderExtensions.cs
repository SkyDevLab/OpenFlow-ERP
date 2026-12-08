using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Events;

namespace OpenFlowErp.Infrastructure.Outbox;

public static class OutboxModelBuilderExtensions
{
    public static ModelBuilder ApplyOutboxConfiguration(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<OutboxMessage>(builder =>
        {
            builder.ToTable("outbox_messages");
            builder.HasKey(m => m.Id);

            builder.Property(m => m.EventId).IsRequired();
            builder.HasIndex(m => m.EventId).IsUnique();

            builder.Property(m => m.EventType).IsRequired().HasMaxLength(200);
            builder.Property(m => m.PayloadJson).IsRequired();
            builder.Property(m => m.Status).IsRequired();
            builder.Property(m => m.AttemptCount).IsRequired();
            builder.Property(m => m.LastAttemptedAtUtc);
            builder.Property(m => m.NextRetryAtUtc);
            builder.Property(m => m.LockedUntilUtc);
            builder.Property(m => m.ProcessedAtUtc);
            builder.Property(m => m.LastError).HasMaxLength(OutboxMessage.MaxErrorLength);
            builder.Property(m => m.OccurredAtUtc).IsRequired();

            builder.HasIndex(m => new { m.Status, m.NextRetryAtUtc, m.OccurredAtUtc });
            builder.HasIndex(m => new { m.Status, m.LockedUntilUtc });
        });

        modelBuilder.Entity<OutboxConsumedEvent>(builder =>
        {
            builder.ToTable("outbox_consumed_events");
            builder.HasKey(e => e.Id);

            builder.Property(e => e.EventId).IsRequired();
            builder.Property(e => e.ConsumerName).IsRequired().HasMaxLength(150);
            builder.Property(e => e.ConsumedAtUtc).IsRequired();

            builder.HasIndex(e => new { e.EventId, e.ConsumerName }).IsUnique();
        });

        return modelBuilder;
    }
}
