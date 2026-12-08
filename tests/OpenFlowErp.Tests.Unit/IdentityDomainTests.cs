using OpenFlowErp.Core.Security;
using OpenFlowErp.Modules.Identity.Domain;

namespace OpenFlowErp.Tests.Unit;

public sealed class IdentityDomainTests
{
    [Fact]
    public void UserAccount_NormalizesEmail_AndRotatesSecurityStampOnDeactivation()
    {
        var user = new UserAccount("  Alice@Example.com ", "  Alice Admin ");
        Assert.Equal("Alice@Example.com", user.Email);
        Assert.Equal("ALICE@EXAMPLE.COM", user.NormalizedEmail);
        Assert.Equal("Alice Admin", user.DisplayName);
        Assert.True(user.IsActive);
        Assert.False(string.IsNullOrWhiteSpace(user.SecurityStamp));

        var initialStamp = user.SecurityStamp;
        user.Deactivate();

        Assert.False(user.IsActive);
        Assert.NotEqual(initialStamp, user.SecurityStamp);

        user.Activate();
        Assert.True(user.IsActive);
    }

    [Fact]
    public void UserAccount_LockoutBehavior_LocksAfterThresholdAndResetsOnSuccess()
    {
        var user = new UserAccount("bob@example.com", "Bob");
        var now = new DateTimeOffset(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

        user.RecordFailedLogin(3, TimeSpan.FromMinutes(15), now);
        user.RecordFailedLogin(3, TimeSpan.FromMinutes(15), now);
        Assert.False(user.IsLockedOut(now));

        user.RecordFailedLogin(3, TimeSpan.FromMinutes(15), now);
        Assert.True(user.IsLockedOut(now.AddMinutes(5)));
        Assert.False(user.IsLockedOut(now.AddMinutes(16)));

        user.RecordSuccessfulLogin(now.AddMinutes(16));
        Assert.Equal(0, user.AccessFailedCount);
        Assert.Null(user.LockoutEndUtc);
        Assert.Equal(now.AddMinutes(16), user.LastLoginAtUtc);
    }

    [Fact]
    public void Role_ProtectsSystemRoleFromRenameDeactivationOrDeletion()
    {
        var systemRole = new Role("Administrator", "Full access", isSystemRole: true);
        Assert.Equal("ADMINISTRATOR", systemRole.NormalizedName);

        Assert.Throws<IdentityDomainException>(() => systemRole.Update("RenamedAdmin", "Updated"));
        Assert.Throws<IdentityDomainException>(() => systemRole.Deactivate());
        Assert.Throws<IdentityDomainException>(() => systemRole.EnsureCanDelete());

        // Updating description only (same normalized name) is allowed
        systemRole.Update("Administrator", "Updated description");
        Assert.Equal("Updated description", systemRole.Description);

        var customRole = new Role("Warehouse Clerk", "Handles stock");
        customRole.Update("Senior Clerk", "Updated");
        customRole.Deactivate();
        customRole.EnsureCanDelete();
        Assert.False(customRole.IsActive);
    }

    [Fact]
    public void Permission_ValidatesCode_AndSupportsObsolescenceAndReactivation()
    {
        Assert.Throws<ArgumentException>(() =>
            new Permission("INVALID", "inventory", "Bad", "Bad code"));

        var def = new PermissionDefinition("inventory.products.read", "inventory", "Read Products", "View products");
        var permission = Permission.FromDefinition(def);
        Assert.False(permission.IsObsolete);

        permission.MarkObsolete();
        Assert.True(permission.IsObsolete);

        var updatedDef = new PermissionDefinition("inventory.products.read", "inventory", "Read Products v2", "Updated desc");
        permission.SynchronizeFromDefinition(updatedDef);

        Assert.False(permission.IsObsolete);
        Assert.Equal("Read Products v2", permission.DisplayName);
        Assert.Equal("Updated desc", permission.Description);
    }

    [Fact]
    public void RefreshToken_Revoke_SetsTimestampReplacementAndIncrementsVersion()
    {
        var now = DateTimeOffset.UtcNow;
        var token = new RefreshToken(Guid.NewGuid(), "hash-123", Guid.NewGuid(), now.AddDays(7), "127.0.0.1");

        Assert.True(token.IsActive(now));
        Assert.Equal(1L, token.Version);

        var replacementId = Guid.NewGuid();
        token.Revoke(now.AddMinutes(5), replacementId);

        Assert.True(token.IsRevoked);
        Assert.False(token.IsActive(now.AddMinutes(5)));
        Assert.Equal(replacementId, token.ReplacedByTokenId);
        Assert.Equal(2L, token.Version);

        Assert.Throws<IdentityDomainException>(() => token.Revoke(now.AddMinutes(6)));
    }

    [Fact]
    public void PasswordResetToken_MarkUsed_PreventsReuse()
    {
        var now = DateTimeOffset.UtcNow;
        var token = new PasswordResetToken(Guid.NewGuid(), "reset-hash", now.AddHours(1));

        Assert.False(token.IsUsed);
        Assert.False(token.IsExpired(now));

        token.MarkUsed(now.AddMinutes(10));
        Assert.True(token.IsUsed);
        Assert.Throws<IdentityDomainException>(() => token.MarkUsed(now.AddMinutes(11)));
    }
}
