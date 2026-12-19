using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Modules.Identity.Domain;
using OpenFlowErp.Modules.Identity.Persistence;
using OpenFlowErp.Modules.Identity.Security;

namespace OpenFlowErp.Modules.Identity.Application;

internal sealed class IdentityAdminService
{
    public const string SystemAdminRoleName = "Administrator";

    private readonly IdentityDbContext _dbContext;
    private readonly IPasswordService _passwordService;
    private readonly IUserAuthorizationCache _authCache;
    private readonly TimeProvider _timeProvider;

    public IdentityAdminService(
        IdentityDbContext dbContext,
        IPasswordService passwordService,
        IUserAuthorizationCache authCache,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _passwordService = passwordService;
        _authCache = authCache;
        _timeProvider = timeProvider;
    }

    public async Task<bool> ProvisionInitialAdminAsync(
        string email,
        string displayName,
        string password,
        CancellationToken ct = default)
    {
        if (await _dbContext.Users.AnyAsync(ct))
        {
            return false;
        }

        _passwordService.ValidatePasswordPolicy(password, email);

        var now = _timeProvider.GetUtcNow();
        var adminRole = await EnsureSystemAdminRoleAsync(now, ct);

        var admin = new UserAccount(email, displayName);
        admin.SetPasswordHash(_passwordService.HashPassword(admin, password));
        _dbContext.Users.Add(admin);

        _dbContext.UserRoles.Add(new UserRole(admin.Id, adminRole.Id, now));
        _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog("InitialAdminProvisioned", now, targetUserId: admin.Id));

        await _dbContext.SaveChangesAsync(ct);
        _authCache.InvalidateAll();
        return true;
    }

    public async Task<IReadOnlyList<UserSummaryDto>> GetUsersAsync(CancellationToken ct) =>
        await _dbContext.Users.AsNoTracking()
            .OrderBy(u => u.Email)
            .Select(u => new UserSummaryDto(u.Id, u.Email, u.DisplayName, u.IsActive, u.LastLoginAtUtc, u.CreatedAtUtc))
            .ToListAsync(ct);

    public async Task<UserProfileDto?> GetUserByIdAsync(Guid userId, CancellationToken ct)
    {
        var user = await _dbContext.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
        {
            return null;
        }

        var roles = await (from ur in _dbContext.UserRoles.AsNoTracking()
                           join r in _dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
                           where ur.UserId == userId && r.IsActive
                           orderby r.Name
                           select r.Name).ToListAsync(ct);

        var perms = await (from ur in _dbContext.UserRoles.AsNoTracking()
                           join r in _dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
                           join rp in _dbContext.RolePermissions.AsNoTracking() on r.Id equals rp.RoleId
                           join p in _dbContext.Permissions.AsNoTracking() on rp.PermissionId equals p.Id
                           where ur.UserId == userId && r.IsActive && !p.IsObsolete
                           orderby p.Code
                           select p.Code).Distinct().ToListAsync(ct);

        return new UserProfileDto(user.Id, user.Email, user.DisplayName, user.IsActive, roles, perms);
    }

    public async Task<UserSummaryDto> CreateUserAsync(
        CreateUserRequest request,
        Guid actorUserId,
        string? ipAddress,
        CancellationToken ct)
    {
        var normalizedEmail = UserAccount.NormalizeEmail(request.Email);
        if (await _dbContext.Users.AnyAsync(u => u.NormalizedEmail == normalizedEmail, ct))
        {
            throw new IdentityServiceException($"User with email '{request.Email}' already exists.", IdentityErrorKind.Conflict);
        }

        _passwordService.ValidatePasswordPolicy(request.Password, request.Email);

        var now = _timeProvider.GetUtcNow();
        var user = new UserAccount(request.Email, request.DisplayName);
        user.SetPasswordHash(_passwordService.HashPassword(user, request.Password));
        _dbContext.Users.Add(user);

        if (request.RoleIds is { Count: > 0 })
        {
            var validRoleIds = await _dbContext.Roles.AsNoTracking()
                .Where(r => request.RoleIds.Contains(r.Id) && r.IsActive)
                .Select(r => r.Id)
                .ToListAsync(ct);

            foreach (var roleId in validRoleIds.Distinct())
            {
                _dbContext.UserRoles.Add(new UserRole(user.Id, roleId, now, actorUserId));
            }
        }

        _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog("UserCreated", now, actorUserId, user.Id, ipAddress: ipAddress));
        await _dbContext.SaveChangesAsync(ct);

        return new UserSummaryDto(user.Id, user.Email, user.DisplayName, user.IsActive, user.LastLoginAtUtc, user.CreatedAtUtc);
    }

    public async Task<UserSummaryDto> UpdateUserAsync(
        Guid id,
        UpdateUserRequest request,
        Guid actorId,
        string? clientIp,
        CancellationToken ct)
    {
        var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Id == id, ct)
            ?? throw new IdentityServiceException($"User '{id}' was not found.", IdentityErrorKind.NotFound);

        user.UpdateProfile(user.Email, request.DisplayName);
        _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog(
            "UserUpdated",
            _timeProvider.GetUtcNow(),
            actorId,
            user.Id,
            detailsJson: System.Text.Json.JsonSerializer.Serialize(new { displayName = user.DisplayName }),
            ipAddress: clientIp));
        await _dbContext.SaveChangesAsync(ct);
        _authCache.InvalidateUser(user.Id);

        return new UserSummaryDto(user.Id, user.Email, user.DisplayName, user.IsActive, user.LastLoginAtUtc, user.CreatedAtUtc);
    }

    public async Task ActivateUserAsync(Guid userId, Guid actorUserId, string? ipAddress, CancellationToken ct)
    {
        var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new IdentityServiceException($"User '{userId}' was not found.", IdentityErrorKind.NotFound);

        user.Activate();
        _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog("UserActivated", _timeProvider.GetUtcNow(), actorUserId, user.Id, ipAddress: ipAddress));
        await _dbContext.SaveChangesAsync(ct);
        _authCache.InvalidateUser(user.Id);
    }

    public async Task DeactivateUserAsync(Guid userId, Guid actorUserId, string? ipAddress, CancellationToken ct)
    {
        var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new IdentityServiceException($"User '{userId}' was not found.", IdentityErrorKind.NotFound);

        if (await IsLastActiveSystemAdminAsync(userId, ct))
        {
            throw new IdentityServiceException("Cannot deactivate the last active system administrator.", IdentityErrorKind.Conflict);
        }

        var now = _timeProvider.GetUtcNow();
        user.Deactivate();

        var activeTokens = await _dbContext.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAtUtc == null)
            .ToListAsync(ct);
        foreach (var token in activeTokens)
        {
            token.Revoke(now);
        }

        _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog("UserDeactivated", now, actorUserId, user.Id, ipAddress: ipAddress));
        await _dbContext.SaveChangesAsync(ct);
        _authCache.InvalidateUser(user.Id);
    }

    public async Task AssignUserRolesAsync(
        Guid userId,
        AssignUserRolesRequest request,
        Guid actorUserId,
        string? ipAddress,
        CancellationToken ct)
    {
        var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new IdentityServiceException($"User '{userId}' was not found.", IdentityErrorKind.NotFound);

        var requestedIds = request.RoleIds.Distinct().ToHashSet();
        var activeRoles = await _dbContext.Roles.AsNoTracking()
            .Where(r => requestedIds.Contains(r.Id) && r.IsActive)
            .ToListAsync(ct);

        if (activeRoles.Count != requestedIds.Count)
        {
            throw new IdentityServiceException("One or more specified roles do not exist or are inactive.");
        }

        var sysAdminRole = await _dbContext.Roles.AsNoTracking()
            .FirstOrDefaultAsync(r => r.NormalizedName == Role.NormalizeName(SystemAdminRoleName), ct);

        if (sysAdminRole is not null && !requestedIds.Contains(sysAdminRole.Id) && await IsLastActiveSystemAdminAsync(userId, ct))
        {
            throw new IdentityServiceException("Cannot remove the system administrator role from the last active administrator.", IdentityErrorKind.Conflict);
        }

        var current = await _dbContext.UserRoles.Where(ur => ur.UserId == userId).ToListAsync(ct);
        _dbContext.UserRoles.RemoveRange(current);

        var now = _timeProvider.GetUtcNow();
        foreach (var roleId in requestedIds)
        {
            _dbContext.UserRoles.Add(new UserRole(userId, roleId, now, actorUserId));
        }

        user.RotateSecurityStamp();
        _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog("UserRolesAssigned", now, actorUserId, userId, ipAddress: ipAddress));
        await _dbContext.SaveChangesAsync(ct);
        _authCache.InvalidateUser(userId);
    }

    public async Task<IReadOnlyList<RoleDto>> GetRolesAsync(CancellationToken ct)
    {
        var roles = await _dbContext.Roles.AsNoTracking().OrderBy(r => r.Name).ToListAsync(ct);
        var rolePerms = await (from rp in _dbContext.RolePermissions.AsNoTracking()
                               join p in _dbContext.Permissions.AsNoTracking() on rp.PermissionId equals p.Id
                               where !p.IsObsolete
                               select new { rp.RoleId, p.Code }).ToListAsync(ct);

        var byRole = rolePerms.GroupBy(x => x.RoleId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(x => x.Code).OrderBy(c => c).ToList());

        return roles.Select(r => new RoleDto(
            r.Id,
            r.Name,
            r.Description,
            r.IsSystemRole,
            r.IsActive,
            byRole.GetValueOrDefault(r.Id, []))).ToList();
    }

    public async Task<RoleDto> CreateRoleAsync(CreateRoleRequest request, Guid actorUserId, string? ipAddress, CancellationToken ct)
    {
        var normalized = Role.NormalizeName(request.Name);
        if (await _dbContext.Roles.AnyAsync(r => r.NormalizedName == normalized, ct))
        {
            throw new IdentityServiceException($"Role '{request.Name}' already exists.", IdentityErrorKind.Conflict);
        }

        var role = new Role(request.Name, request.Description);
        _dbContext.Roles.Add(role);
        _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog("RoleCreated", _timeProvider.GetUtcNow(), actorUserId, detailsJson: JsonSerializer.Serialize(new { role = role.Name }), ipAddress: ipAddress));
        await _dbContext.SaveChangesAsync(ct);

        return new RoleDto(role.Id, role.Name, role.Description, role.IsSystemRole, role.IsActive, []);
    }

    public async Task<RoleDto> UpdateRoleAsync(Guid roleId, UpdateRoleRequest request, Guid actorUserId, string? ipAddress, CancellationToken ct)
    {
        var role = await _dbContext.Roles.FirstOrDefaultAsync(r => r.Id == roleId, ct)
            ?? throw new IdentityServiceException($"Role '{roleId}' was not found.", IdentityErrorKind.NotFound);

        var normalized = Role.NormalizeName(request.Name);
        if (await _dbContext.Roles.AnyAsync(r => r.Id != roleId && r.NormalizedName == normalized, ct))
        {
            throw new IdentityServiceException($"Role '{request.Name}' already exists.", IdentityErrorKind.Conflict);
        }

        role.Update(request.Name, request.Description);
        _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog("RoleUpdated", _timeProvider.GetUtcNow(), actorUserId, detailsJson: JsonSerializer.Serialize(new { role = role.Name }), ipAddress: ipAddress));
        await _dbContext.SaveChangesAsync(ct);
        _authCache.InvalidateAll();

        var roles = await GetRolesAsync(ct);
        return roles.First(r => r.Id == roleId);
    }

    public async Task AssignRolePermissionsAsync(
        Guid roleId,
        AssignRolePermissionsRequest request,
        Guid actorUserId,
        string? ipAddress,
        CancellationToken ct)
    {
        var role = await _dbContext.Roles.FirstOrDefaultAsync(r => r.Id == roleId, ct)
            ?? throw new IdentityServiceException($"Role '{roleId}' was not found.", IdentityErrorKind.NotFound);

        var requestedCodes = request.PermissionCodes.Distinct(StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        var permissions = await _dbContext.Permissions.AsNoTracking()
            .Where(p => requestedCodes.Contains(p.Code) && !p.IsObsolete)
            .ToListAsync(ct);

        if (permissions.Count != requestedCodes.Count)
        {
            throw new IdentityServiceException("One or more permission codes do not exist or are obsolete.");
        }

        var current = await _dbContext.RolePermissions.Where(rp => rp.RoleId == roleId).ToListAsync(ct);
        _dbContext.RolePermissions.RemoveRange(current);

        var now = _timeProvider.GetUtcNow();
        foreach (var perm in permissions)
        {
            _dbContext.RolePermissions.Add(new RolePermission(roleId, perm.Id, now));
        }

        _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog("RolePermissionsUpdated", now, actorUserId, detailsJson: JsonSerializer.Serialize(new { role = role.Name }), ipAddress: ipAddress));
        await _dbContext.SaveChangesAsync(ct);
        _authCache.InvalidateAll();
    }

    public async Task<IReadOnlyList<PermissionDto>> GetPermissionsAsync(bool includeObsolete, CancellationToken ct)
    {
        var query = _dbContext.Permissions.AsNoTracking();
        if (!includeObsolete)
        {
            query = query.Where(p => !p.IsObsolete);
        }

        return await query
            .OrderBy(p => p.ModuleName)
            .ThenBy(p => p.Code)
            .Select(p => new PermissionDto(p.Id, p.Code, p.ModuleName, p.DisplayName, p.Description, p.IsObsolete))
            .ToListAsync(ct);
    }

    private async Task<Role> EnsureSystemAdminRoleAsync(DateTimeOffset now, CancellationToken ct)
    {
        var normalized = Role.NormalizeName(SystemAdminRoleName);
        var role = await _dbContext.Roles.FirstOrDefaultAsync(r => r.NormalizedName == normalized, ct);
        if (role is null)
        {
            role = new Role(SystemAdminRoleName, "Full system administrator role", isSystemRole: true);
            _dbContext.Roles.Add(role);
        }

        var activePerms = await _dbContext.Permissions.AsNoTracking().Where(p => !p.IsObsolete).ToListAsync(ct);
        var existingPermIds = await _dbContext.RolePermissions.AsNoTracking()
            .Where(rp => rp.RoleId == role.Id)
            .Select(rp => rp.PermissionId)
            .ToListAsync(ct);
        var existingSet = existingPermIds.ToHashSet();

        foreach (var perm in activePerms)
        {
            if (!existingSet.Contains(perm.Id))
            {
                _dbContext.RolePermissions.Add(new RolePermission(role.Id, perm.Id, now));
            }
        }

        return role;
    }

    private async Task<bool> IsLastActiveSystemAdminAsync(Guid userId, CancellationToken ct)
    {
        var normalized = Role.NormalizeName(SystemAdminRoleName);
        var adminUserIds = await (from ur in _dbContext.UserRoles.AsNoTracking()
                                  join r in _dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
                                  join u in _dbContext.Users.AsNoTracking() on ur.UserId equals u.Id
                                  where r.NormalizedName == normalized && r.IsActive && u.IsActive
                                  select u.Id)
            .Distinct()
            .ToListAsync(ct);

        return adminUserIds.Count == 1 && adminUserIds[0] == userId;
    }
}
