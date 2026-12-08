using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using OpenFlowErp.Core.Security;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Identity.Domain;
using OpenFlowErp.Modules.Identity.Persistence;
using OpenFlowErp.Modules.Identity.Security;

namespace OpenFlowErp.Modules.Identity.Application;

internal interface IUserAuthorizationCache
{
    void InvalidateUser(Guid userId);

    void InvalidateAll();
}

internal sealed class IdentityPermissionSynchronizer
{
    private readonly IdentityDbContext _dbContext;
    private readonly PermissionCatalog _catalog;

    public IdentityPermissionSynchronizer(IdentityDbContext dbContext, PermissionCatalog catalog)
    {
        _dbContext = dbContext;
        _catalog = catalog;
    }

    public async Task SynchronizeAsync(CancellationToken ct = default)
    {
        var defined = _catalog.Permissions;
        var definedByCode = defined.ToDictionary(p => p.Code, StringComparer.Ordinal);

        var existing = await _dbContext.Permissions.ToListAsync(ct);
        var existingByCode = existing.ToDictionary(p => p.Code, StringComparer.Ordinal);

        foreach (var def in defined)
        {
            if (existingByCode.TryGetValue(def.Code, out var entity))
            {
                entity.SynchronizeFromDefinition(def);
            }
            else
            {
                _dbContext.Permissions.Add(Permission.FromDefinition(def));
            }
        }

        foreach (var entity in existing)
        {
            if (!definedByCode.ContainsKey(entity.Code) && !entity.IsObsolete)
            {
                entity.MarkObsolete();
            }
        }

        await _dbContext.SaveChangesAsync(ct);
    }
}

internal sealed class IdentityPermissionChecker : IPermissionChecker, IUserAuthorizationCache
{
    private const string CacheVersionKey = "identity:authz:epoch";

    private readonly IdentityDbContext _dbContext;
    private readonly IMemoryCache _cache;
    private readonly IdentitySecurityOptions _options;

    public IdentityPermissionChecker(
        IdentityDbContext dbContext,
        IMemoryCache cache,
        IOptions<IdentitySecurityOptions> options)
    {
        _dbContext = dbContext;
        _cache = cache;
        _options = options.Value;
    }

    public async Task<bool> HasPermissionAsync(
        ClaimsPrincipal user,
        string permissionCode,
        CancellationToken cancellationToken = default)
    {
        var userIdValue = user.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? user.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!Guid.TryParse(userIdValue, out var userId))
        {
            return false;
        }

        var tokenStamp = user.FindFirstValue(JwtTokenService.SecurityStampClaimType);
        if (string.IsNullOrWhiteSpace(tokenStamp))
        {
            return false;
        }

        var snapshot = await GetOrLoadSnapshotAsync(userId, cancellationToken);
        if (snapshot is null || !snapshot.IsActive)
        {
            return false;
        }

        if (!string.Equals(snapshot.SecurityStamp, tokenStamp, StringComparison.Ordinal))
        {
            return false;
        }

        return snapshot.Permissions.Contains(permissionCode);
    }

    public void InvalidateUser(Guid userId) => _cache.Remove(GetUserCacheKey(userId));

    public void InvalidateAll() => _cache.Set(CacheVersionKey, Guid.NewGuid().ToString("N"));

    private async Task<UserAuthSnapshot?> GetOrLoadSnapshotAsync(Guid userId, CancellationToken ct)
    {
        var epoch = _cache.GetOrCreate(CacheVersionKey, _ => Guid.NewGuid().ToString("N"))!;
        var cacheKey = GetUserCacheKey(userId);

        if (_cache.TryGetValue(cacheKey, out UserAuthSnapshot? cached)
            && cached is not null
            && string.Equals(cached.Epoch, epoch, StringComparison.Ordinal))
        {
            return cached;
        }

        var userRow = await _dbContext.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.IsActive, u.SecurityStamp })
            .FirstOrDefaultAsync(ct);

        if (userRow is null)
        {
            return null;
        }

        HashSet<string> permissions;
        if (!userRow.IsActive)
        {
            permissions = new HashSet<string>(StringComparer.Ordinal);
        }
        else
        {
            var codes = await (from ur in _dbContext.UserRoles.AsNoTracking()
                               join r in _dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
                               join rp in _dbContext.RolePermissions.AsNoTracking() on r.Id equals rp.RoleId
                               join p in _dbContext.Permissions.AsNoTracking() on rp.PermissionId equals p.Id
                               where ur.UserId == userId && r.IsActive && !p.IsObsolete
                               select p.Code)
                .Distinct()
                .ToListAsync(ct);

            permissions = new HashSet<string>(codes, StringComparer.Ordinal);
        }

        var snapshot = new UserAuthSnapshot(epoch, userRow.IsActive, userRow.SecurityStamp, permissions);
        var ttl = TimeSpan.FromSeconds(_options.SecurityStampCacheSeconds > 0 ? _options.SecurityStampCacheSeconds : 30);
        _cache.Set(cacheKey, snapshot, ttl);

        return snapshot;
    }

    private static string GetUserCacheKey(Guid userId) => $"identity:authz:user:{userId:N}";

    private sealed record UserAuthSnapshot(string Epoch, bool IsActive, string SecurityStamp, HashSet<string> Permissions);
}
