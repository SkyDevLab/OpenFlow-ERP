using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Identity.Domain;

/// <summary>
/// Stores a cryptographic hash of an opaque refresh token for rotation and replay detection.
/// </summary>
public sealed class RefreshToken : EntityBase
{
    private RefreshToken()
    {
    }

    public RefreshToken(
        Guid userId,
        string tokenHash,
        Guid tokenFamilyId,
        DateTimeOffset expiresAtUtc,
        string? createdByIp = null)
    {
        if (userId == Guid.Empty)
        {
            throw new IdentityDomainException("UserId is required.");
        }

        if (string.IsNullOrWhiteSpace(tokenHash))
        {
            throw new IdentityDomainException("TokenHash is required.");
        }

        if (tokenFamilyId == Guid.Empty)
        {
            throw new IdentityDomainException("TokenFamilyId is required.");
        }

        UserId = userId;
        TokenHash = tokenHash.Trim();
        TokenFamilyId = tokenFamilyId;
        ExpiresAtUtc = expiresAtUtc;
        CreatedByIp = string.IsNullOrWhiteSpace(createdByIp) ? null : createdByIp.Trim();
        Version = 1L;
    }

    public Guid UserId { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public Guid TokenFamilyId { get; private set; }

    public DateTimeOffset ExpiresAtUtc { get; private set; }

    public DateTimeOffset? RevokedAtUtc { get; private set; }

    public Guid? ReplacedByTokenId { get; private set; }

    public string? CreatedByIp { get; private set; }

    public long Version { get; private set; }

    public bool IsRevoked => RevokedAtUtc.HasValue;

    public bool IsExpired(DateTimeOffset nowUtc) => ExpiresAtUtc <= nowUtc;

    public bool IsActive(DateTimeOffset nowUtc) => !IsRevoked && !IsExpired(nowUtc);

    public void Revoke(DateTimeOffset nowUtc, Guid? replacedByTokenId = null)
    {
        if (RevokedAtUtc.HasValue)
        {
            throw new IdentityDomainException("Refresh token is already revoked.");
        }

        RevokedAtUtc = nowUtc;
        ReplacedByTokenId = replacedByTokenId;
        Version++;
    }
}
