using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Identity.Domain;

/// <summary>
/// Append-only audit record for security-sensitive Identity events.
/// </summary>
public sealed class SecurityAuditLog : EntityBase
{
    private SecurityAuditLog()
    {
    }

    public SecurityAuditLog(
        string eventType,
        DateTimeOffset occurredAtUtc,
        Guid? actorUserId = null,
        Guid? targetUserId = null,
        string? detailsJson = null,
        string? ipAddress = null)
    {
        if (string.IsNullOrWhiteSpace(eventType))
        {
            throw new IdentityDomainException("EventType is required.");
        }

        EventType = eventType.Trim();
        OccurredAtUtc = occurredAtUtc;
        ActorUserId = actorUserId;
        TargetUserId = targetUserId;
        DetailsJson = string.IsNullOrWhiteSpace(detailsJson) ? null : detailsJson.Trim();
        IpAddress = string.IsNullOrWhiteSpace(ipAddress) ? null : ipAddress.Trim();
    }

    public string EventType { get; private set; } = string.Empty;

    public Guid? ActorUserId { get; private set; }

    public Guid? TargetUserId { get; private set; }

    public string? DetailsJson { get; private set; }

    public string? IpAddress { get; private set; }

    public DateTimeOffset OccurredAtUtc { get; private set; }
}
