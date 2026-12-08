using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Identity.Domain;

/// <summary>
/// Represents an application user account owned by the Identity module.
/// </summary>
public sealed class UserAccount : EntityBase
{
    private UserAccount()
    {
    }

    public UserAccount(string email, string displayName)
    {
        UpdateProfile(email, displayName);
        SecurityStamp = Guid.NewGuid().ToString("N");
        IsActive = true;
    }

    public string Email { get; private set; } = string.Empty;

    public string NormalizedEmail { get; private set; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public string? PasswordHash { get; private set; }

    public string SecurityStamp { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    public int AccessFailedCount { get; private set; }

    public DateTimeOffset? LockoutEndUtc { get; private set; }

    public DateTimeOffset? LastLoginAtUtc { get; private set; }

    public static string NormalizeEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            throw new IdentityDomainException("Email is required.");
        }

        return email.Trim().ToUpperInvariant();
    }

    public void UpdateProfile(string email, string displayName)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            throw new IdentityDomainException("Email is required.");
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new IdentityDomainException("Display name is required.");
        }

        Email = email.Trim();
        NormalizedEmail = NormalizeEmail(email);
        DisplayName = displayName.Trim();
    }

    public void SetPasswordHash(string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new IdentityDomainException("Password hash is required.");
        }

        PasswordHash = passwordHash;
        RotateSecurityStamp();
    }

    public void RotateSecurityStamp() => SecurityStamp = Guid.NewGuid().ToString("N");

    public void Activate()
    {
        IsActive = true;
        AccessFailedCount = 0;
        LockoutEndUtc = null;
    }

    public void Deactivate()
    {
        IsActive = false;
        RotateSecurityStamp();
    }

    public bool IsLockedOut(DateTimeOffset nowUtc) =>
        LockoutEndUtc.HasValue && LockoutEndUtc.Value > nowUtc;

    public void RecordFailedLogin(int maxFailedAttempts, TimeSpan lockoutDuration, DateTimeOffset nowUtc)
    {
        if (maxFailedAttempts <= 0)
        {
            throw new IdentityDomainException("Max failed attempts must be positive.");
        }

        AccessFailedCount++;
        if (AccessFailedCount >= maxFailedAttempts)
        {
            LockoutEndUtc = nowUtc.Add(lockoutDuration);
        }
    }

    public void RecordSuccessfulLogin(DateTimeOffset nowUtc)
    {
        AccessFailedCount = 0;
        LockoutEndUtc = null;
        LastLoginAtUtc = nowUtc;
    }
}
