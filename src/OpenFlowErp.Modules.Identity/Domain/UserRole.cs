namespace OpenFlowErp.Modules.Identity.Domain;

/// <summary>
/// Associates a <see cref="UserAccount"/> with a <see cref="Role"/>.
/// </summary>
public sealed class UserRole
{
    private UserRole()
    {
    }

    public UserRole(Guid userId, Guid roleId, DateTimeOffset assignedAtUtc, Guid? assignedByUserId = null)
    {
        if (userId == Guid.Empty)
        {
            throw new IdentityDomainException("UserId is required.");
        }

        if (roleId == Guid.Empty)
        {
            throw new IdentityDomainException("RoleId is required.");
        }

        UserId = userId;
        RoleId = roleId;
        AssignedAtUtc = assignedAtUtc;
        AssignedByUserId = assignedByUserId;
    }

    public Guid UserId { get; private set; }

    public Guid RoleId { get; private set; }

    public DateTimeOffset AssignedAtUtc { get; private set; }

    public Guid? AssignedByUserId { get; private set; }
}
