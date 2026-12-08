using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Identity.Domain;

/// <summary>
/// Stores a cryptographic hash of a single-use password reset token.
/// </summary>
public sealed class PasswordResetToken : EntityBase
{
    private PasswordResetToken()
    {
    }

    public PasswordResetToken(Guid userId, string tokenHash, DateTimeOffset expiresAtUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new IdentityDomainException("UserId is required.");
        }

        if (string.IsNullOrWhiteSpace(tokenHash))
        {
            throw new IdentityDomainException("TokenHash is required.");
        }

        UserId = userId;
        TokenHash = tokenHash.Trim();
        ExpiresAtUtc = expiresAtUtc;
    }

    public Guid UserId { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset ExpiresAtUtc { get; private set; }

    public DateTimeOffset? UsedAtUtc { get; private set; }

    public bool IsUsed => UsedAtUtc.HasValue;

    public bool IsExpired(DateTimeOffset nowUtc) => ExpiresAtUtc <= nowUtc;

    public void MarkUsed(DateTimeOffset nowUtc)
    {
        if (UsedAtUtc.HasValue)
        {
            throw new IdentityDomainException("Password reset token has already been used.");
        }

        UsedAtUtc = nowUtc;
    }
}
