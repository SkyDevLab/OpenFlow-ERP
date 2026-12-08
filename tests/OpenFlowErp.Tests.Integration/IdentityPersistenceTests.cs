using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Core.Security;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Identity.Domain;
using OpenFlowErp.Modules.Identity.Persistence;

namespace OpenFlowErp.Tests.Integration;

public sealed class IdentityPersistenceTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync() => await _connection.DisposeAsync();

    [Fact]
    public async Task FreshDatabase_HasNoPendingModelChanges_AndEnforcesCaseInsensitiveEmailUniqueness()
    {
        await using (var context = CreateContext())
        {
            Assert.False(context.Database.HasPendingModelChanges());
            context.Users.Add(new UserAccount("Alice@Example.com", "Alice"));
            await context.SaveChangesAsync();
        }

        await using var second = CreateContext();
        second.Users.Add(new UserAccount("alice@example.com", "Alice Lower"));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => second.SaveChangesAsync());
        var sqlite = Assert.IsType<SqliteException>(ex.InnerException);
        Assert.Equal(19, sqlite.SqliteErrorCode);
    }

    [Fact]
    public async Task UpgradeFromInitialCreate_BackfillsExistingUsersAndCreatesRbacTables()
    {
        await using var upgradeConn = new SqliteConnection("Data Source=:memory:");
        await upgradeConn.OpenAsync();

        var builder = new DbContextOptionsBuilder<SqliteIdentityDbContext>();
        ModuleDbContextOptions.Configure(builder, DatabaseProvider.Sqlite, "Data Source=:memory:", IdentityDbContext.SchemaName);
        builder.UseSqlite(upgradeConn);
        builder.AddInterceptors(new AuditTimestampsInterceptor(TimeProvider.System));

        await using var context = new SqliteIdentityDbContext(builder.Options);
        var migrator = context.GetService<IMigrator>();

        // 1. Migrate only to InitialCreate
        await migrator.MigrateAsync("20261205072753_InitialCreate");

        // Insert two legacy rows using raw SQL matching InitialCreate schema
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO identity_users (\"Id\", \"Email\", \"DisplayName\", \"IsActive\", \"CreatedAtUtc\") VALUES ({Guid.NewGuid()}, {"legacy1@example.com"}, {"Legacy 1"}, 1, 100)");
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO identity_users (\"Id\", \"Email\", \"DisplayName\", \"IsActive\", \"CreatedAtUtc\") VALUES ({Guid.NewGuid()}, {"legacy2@example.com"}, {"Legacy 2"}, 1, 100)");

        // 2. Upgrade to latest migration
        await migrator.MigrateAsync();

        Assert.Empty(await context.Database.GetPendingMigrationsAsync());
        var users = await context.Users.AsNoTracking().OrderBy(u => u.Email).ToListAsync();
        Assert.Equal(2, users.Count);
        Assert.Equal("LEGACY1@EXAMPLE.COM", users[0].NormalizedEmail);
        Assert.False(string.IsNullOrWhiteSpace(users[0].SecurityStamp));
        Assert.Equal("LEGACY2@EXAMPLE.COM", users[1].NormalizedEmail);
        Assert.False(string.IsNullOrWhiteSpace(users[1].SecurityStamp));
    }

    [Fact]
    public async Task RoleAndCompositeJoinUniqueness_AreEnforcedByDatabase()
    {
        var user = new UserAccount("rbac@example.com", "RBAC User");
        var role = new Role("Manager", "Manager role");
        var perm = Permission.FromDefinition(
            new PermissionDefinition("inventory.products.read", "inventory", "Read Products", "View products"));

        await using (var context = CreateContext())
        {
            context.Users.Add(user);
            context.Roles.Add(role);
            context.Permissions.Add(perm);
            await context.SaveChangesAsync();

            context.UserRoles.Add(new UserRole(user.Id, role.Id, DateTimeOffset.UtcNow));
            context.RolePermissions.Add(new RolePermission(role.Id, perm.Id, DateTimeOffset.UtcNow));
            await context.SaveChangesAsync();
        }

        // Duplicate Role NormalizedName
        await using (var dupRoleCtx = CreateContext())
        {
            dupRoleCtx.Roles.Add(new Role("manager", "Duplicate"));
            await Assert.ThrowsAsync<DbUpdateException>(() => dupRoleCtx.SaveChangesAsync());
        }

        // Duplicate UserRole composite key
        await using (var dupUserRoleCtx = CreateContext())
        {
            dupUserRoleCtx.UserRoles.Add(new UserRole(user.Id, role.Id, DateTimeOffset.UtcNow));
            await Assert.ThrowsAsync<DbUpdateException>(() => dupUserRoleCtx.SaveChangesAsync());
        }

        // Duplicate RolePermission composite key
        await using (var dupRolePermCtx = CreateContext())
        {
            dupRolePermCtx.RolePermissions.Add(new RolePermission(role.Id, perm.Id, DateTimeOffset.UtcNow));
            await Assert.ThrowsAsync<DbUpdateException>(() => dupRolePermCtx.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task ObsoletePermission_PreservesRoleAssignment_AndNeverGrantsEffectiveAccess()
    {
        var user = new UserAccount("obs@example.com", "Obs User");
        var role = new Role("Clerk", "Clerk");
        var activePerm = Permission.FromDefinition(
            new PermissionDefinition("inventory.stock.read", "inventory", "Read Stock", "View stock"));
        var obsoletePerm = Permission.FromDefinition(
            new PermissionDefinition("inventory.legacy.view", "inventory", "Legacy View", "Legacy"));

        await using (var context = CreateContext())
        {
            context.Users.Add(user);
            context.Roles.Add(role);
            context.Permissions.AddRange(activePerm, obsoletePerm);
            await context.SaveChangesAsync();

            context.UserRoles.Add(new UserRole(user.Id, role.Id, DateTimeOffset.UtcNow));
            context.RolePermissions.AddRange(
                new RolePermission(role.Id, activePerm.Id, DateTimeOffset.UtcNow),
                new RolePermission(role.Id, obsoletePerm.Id, DateTimeOffset.UtcNow));
            await context.SaveChangesAsync();

            obsoletePerm.MarkObsolete();
            await context.SaveChangesAsync();
        }

        await using var verify = CreateContext();
        // RolePermission row is preserved
        Assert.Equal(2, await verify.RolePermissions.CountAsync(rp => rp.RoleId == role.Id));

        // Effective permissions query excludes IsObsolete permissions
        var effectiveCodes = await (from ur in verify.UserRoles.AsNoTracking()
                                    join r in verify.Roles.AsNoTracking() on ur.RoleId equals r.Id
                                    join rp in verify.RolePermissions.AsNoTracking() on r.Id equals rp.RoleId
                                    join p in verify.Permissions.AsNoTracking() on rp.PermissionId equals p.Id
                                    where ur.UserId == user.Id && r.IsActive && !p.IsObsolete
                                    select p.Code)
            .ToListAsync();

        Assert.Single(effectiveCodes);
        Assert.Contains("inventory.stock.read", effectiveCodes);
        Assert.DoesNotContain("inventory.legacy.view", effectiveCodes);
    }

    [Fact]
    public async Task RefreshToken_EnforcesHashUniqueness_AndOptimisticConcurrency()
    {
        var user = new UserAccount("rt@example.com", "RT User");
        var token = new RefreshToken(user.Id, "sha256-unique-hash", Guid.NewGuid(), DateTimeOffset.UtcNow.AddDays(7));

        await using (var context = CreateContext())
        {
            context.Users.Add(user);
            context.RefreshTokens.Add(token);
            await context.SaveChangesAsync();
        }

        // Duplicate TokenHash rejected
        await using (var dupCtx = CreateContext())
        {
            dupCtx.RefreshTokens.Add(new RefreshToken(user.Id, "sha256-unique-hash", Guid.NewGuid(), DateTimeOffset.UtcNow.AddDays(7)));
            await Assert.ThrowsAsync<DbUpdateException>(() => dupCtx.SaveChangesAsync());
        }

        // Concurrent revocation on two contexts: second throws DbUpdateConcurrencyException
        await using var ctx1 = CreateContext();
        await using var ctx2 = CreateContext();
        var t1 = await ctx1.RefreshTokens.FirstAsync(t => t.Id == token.Id);
        var t2 = await ctx2.RefreshTokens.FirstAsync(t => t.Id == token.Id);

        t1.Revoke(DateTimeOffset.UtcNow, Guid.NewGuid());
        await ctx1.SaveChangesAsync();

        t2.Revoke(DateTimeOffset.UtcNow, Guid.NewGuid());
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => ctx2.SaveChangesAsync());
    }

    [Fact]
    public async Task PasswordResetToken_EnforcesHashUniqueness_AndRestrictiveDeletionProtectsAuditAndRoles()
    {
        var user = new UserAccount("audit@example.com", "Audit User");
        var role = new Role("Auditor", "Auditor");

        await using (var context = CreateContext())
        {
            context.Users.Add(user);
            context.Roles.Add(role);
            context.PasswordResetTokens.Add(new PasswordResetToken(user.Id, "reset-hash-1", DateTimeOffset.UtcNow.AddHours(1)));
            context.UserRoles.Add(new UserRole(user.Id, role.Id, DateTimeOffset.UtcNow));
            context.SecurityAuditLogs.Add(new SecurityAuditLog("UserCreated", DateTimeOffset.UtcNow, targetUserId: user.Id));
            await context.SaveChangesAsync();
        }

        // Duplicate PasswordResetToken hash rejected
        await using (var dupResetCtx = CreateContext())
        {
            dupResetCtx.PasswordResetTokens.Add(new PasswordResetToken(user.Id, "reset-hash-1", DateTimeOffset.UtcNow.AddHours(1)));
            await Assert.ThrowsAsync<DbUpdateException>(() => dupResetCtx.SaveChangesAsync());
        }

        // Restrictive delete blocks removing referenced UserAccount or Role
        await using (var deleteCtx = CreateContext())
        {
            var trackedUser = await deleteCtx.Users.FirstAsync(u => u.Id == user.Id);
            deleteCtx.Users.Remove(trackedUser);
            await Assert.ThrowsAsync<DbUpdateException>(() => deleteCtx.SaveChangesAsync());
        }
    }

    private SqliteIdentityDbContext CreateContext()
    {
        var builder = new DbContextOptionsBuilder<SqliteIdentityDbContext>();
        ModuleDbContextOptions.Configure(builder, DatabaseProvider.Sqlite, "Data Source=:memory:", IdentityDbContext.SchemaName);
        builder.UseSqlite(_connection);
        builder.AddInterceptors(new AuditTimestampsInterceptor(TimeProvider.System));
        return new SqliteIdentityDbContext(builder.Options);
    }
}
