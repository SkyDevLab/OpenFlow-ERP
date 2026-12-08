namespace OpenFlowErp.Core.Domain;

/// <summary>
/// Base class for domain entities with identity and audit timestamps.
/// </summary>
/// <remarks>
/// Audit timestamps are maintained by the persistence layer (a SaveChanges interceptor) and are always UTC.
/// They are not settable from domain code.
/// </remarks>
public abstract class EntityBase
{
    public Guid Id { get; protected set; } = Guid.NewGuid();

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? UpdatedAtUtc { get; private set; }
}
