using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using OpenFlowErp.Modules.Identity.Domain;
using OpenFlowErp.Modules.Identity.Persistence;
using OpenFlowErp.Modules.Identity.Security;

namespace OpenFlowErp.Modules.Identity.Application;

internal sealed class IdentityAuthService
{
    private const int MaxConcurrencyRetries = 5;

    private readonly IdentityDbContext _dbContext;
    private readonly IPasswordService _passwordService;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly IPasswordResetNotifier _passwordResetNotifier;
    private readonly IUserAuthorizationCache _authCache;
    private readonly IdentityJwtOptions _jwtOptions;
    private readonly IdentitySecurityOptions _securityOptions;
    private readonly TimeProvider _timeProvider;

    public IdentityAuthService(
        IdentityDbContext dbContext,
        IPasswordService passwordService,
        IJwtTokenService jwtTokenService,
        IPasswordResetNotifier passwordResetNotifier,
        IUserAuthorizationCache authCache,
        IOptions<IdentityJwtOptions> jwtOptions,
        IOptions<IdentitySecurityOptions> securityOptions,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _passwordService = passwordService;
        _jwtTokenService = jwtTokenService;
        _passwordResetNotifier = passwordResetNotifier;
        _authCache = authCache;
        _jwtOptions = jwtOptions.Value;
        _securityOptions = securityOptions.Value;
        _timeProvider = timeProvider;
    }

    public async Task<AuthIssueResult> LoginAsync(
        LoginRequest request,
        string? ipAddress,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
        {
            throw new IdentityServiceException("Invalid email or password.", IdentityErrorKind.Unauthorized);
        }

        var normalizedEmail = UserAccount.NormalizeEmail(request.Email);
        var now = _timeProvider.GetUtcNow();

        var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, ct);
        if (user is null)
        {
            // Constant-time dummy check to mitigate account enumeration.
            _ = _passwordService.VerifyPassword(new UserAccount("dummy@example.invalid", "Dummy"), request.Password);
            _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog("LoginFailed", now, detailsJson: "{\"reason\":\"unknown_user\"}", ipAddress: ipAddress));
            await _dbContext.SaveChangesAsync(ct);
            throw new IdentityServiceException("Invalid email or password.", IdentityErrorKind.Unauthorized);
        }

        if (!user.IsActive)
        {
            _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog("LoginFailed", now, targetUserId: user.Id, detailsJson: "{\"reason\":\"inactive\"}", ipAddress: ipAddress));
            await _dbContext.SaveChangesAsync(ct);
            throw new IdentityServiceException("Invalid email or password.", IdentityErrorKind.Unauthorized);
        }

        if (user.IsLockedOut(now))
        {
            _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog("LoginFailed", now, targetUserId: user.Id, detailsJson: "{\"reason\":\"locked_out\"}", ipAddress: ipAddress));
            await _dbContext.SaveChangesAsync(ct);
            throw new IdentityServiceException("Invalid email or password.", IdentityErrorKind.Unauthorized);
        }

        var verification = _passwordService.VerifyPassword(user, request.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            user.RecordFailedLogin(
                _securityOptions.MaxFailedAccessAttempts,
                TimeSpan.FromMinutes(_securityOptions.LockoutMinutes),
                now);

            var eventType = user.IsLockedOut(now) ? "AccountLocked" : "LoginFailed";
            _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog(eventType, now, targetUserId: user.Id, ipAddress: ipAddress));
            await _dbContext.SaveChangesAsync(ct);

            throw new IdentityServiceException("Invalid email or password.", IdentityErrorKind.Unauthorized);
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.SetPasswordHash(_passwordService.HashPassword(user, request.Password));
        }

        user.RecordSuccessfulLogin(now);

        var (rawRefresh, refreshEntity) = CreateRefreshTokenEntity(user.Id, Guid.NewGuid(), now, ipAddress);
        _dbContext.RefreshTokens.Add(refreshEntity);
        _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog("LoginSucceeded", now, actorUserId: user.Id, targetUserId: user.Id, ipAddress: ipAddress));
        await _dbContext.SaveChangesAsync(ct);

        var (accessToken, accessExpires) = _jwtTokenService.CreateAccessToken(user);
        var profile = await BuildUserProfileAsync(user, ct);

        return new AuthIssueResult(accessToken, accessExpires, rawRefresh, refreshEntity.ExpiresAtUtc, profile);
    }

    public async Task<AuthIssueResult> RefreshAsync(
        string rawRefreshToken,
        string? ipAddress,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
        {
            throw new IdentityServiceException("Refresh token is required.", IdentityErrorKind.Unauthorized);
        }

        var tokenHash = TokenHasher.HashToken(rawRefreshToken);

        for (var attempt = 1; attempt <= MaxConcurrencyRetries; attempt++)
        {
            _dbContext.ChangeTracker.Clear();
            await using var tx = await _dbContext.Database.BeginTransactionAsync(ct);
            try
            {
                var now = _timeProvider.GetUtcNow();
                var existing = await _dbContext.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

                if (existing is null)
                {
                    throw new IdentityServiceException("Invalid refresh token.", IdentityErrorKind.Unauthorized);
                }

                if (existing.IsRevoked)
                {
                    // Confirmed replay: revoke entire token family and commit before rejecting.
                    await RevokeTokenFamilyAsync(existing.TokenFamilyId, now, ct);
                    _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog(
                        "RefreshTokenReplayDetected",
                        now,
                        targetUserId: existing.UserId,
                        detailsJson: $"{{\"familyId\":\"{existing.TokenFamilyId}\"}}",
                        ipAddress: ipAddress));
                    await _dbContext.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);

                    throw new IdentityServiceException("Refresh token has been revoked.", IdentityErrorKind.Unauthorized);
                }

                if (existing.IsExpired(now))
                {
                    throw new IdentityServiceException("Refresh token has expired.", IdentityErrorKind.Unauthorized);
                }

                var user = await _dbContext.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == existing.UserId, ct);
                if (user is null || !user.IsActive)
                {
                    existing.Revoke(now);
                    await _dbContext.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                    throw new IdentityServiceException("User account is inactive.", IdentityErrorKind.Unauthorized);
                }

                var (newRawRefresh, newRefreshEntity) = CreateRefreshTokenEntity(user.Id, existing.TokenFamilyId, now, ipAddress);
                _dbContext.RefreshTokens.Add(newRefreshEntity);
                existing.Revoke(now, newRefreshEntity.Id);

                await _dbContext.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                var (accessToken, accessExpires) = _jwtTokenService.CreateAccessToken(user);
                var profile = await BuildUserProfileAsync(user, ct);

                return new AuthIssueResult(accessToken, accessExpires, newRawRefresh, newRefreshEntity.ExpiresAtUtc, profile);
            }
            catch (Exception ex) when (attempt < MaxConcurrencyRetries && IsRetryableConcurrency(ex))
            {
                await tx.RollbackAsync(ct);
                await Task.Delay(TimeSpan.FromMilliseconds(15 * attempt), ct);
            }
        }

        throw new IdentityServiceException("Concurrent refresh token conflict. Please re-authenticate.", IdentityErrorKind.Unauthorized);
    }

    public async Task LogoutAsync(
        Guid userId,
        string? rawRefreshToken,
        string? ipAddress,
        CancellationToken ct)
    {
        var now = _timeProvider.GetUtcNow();

        if (!string.IsNullOrWhiteSpace(rawRefreshToken))
        {
            var tokenHash = TokenHasher.HashToken(rawRefreshToken);
            var token = await _dbContext.RefreshTokens.AsNoTracking()
                .FirstOrDefaultAsync(t => t.TokenHash == tokenHash && t.UserId == userId, ct);

            if (token is not null)
            {
                await RevokeTokenFamilyAsync(token.TokenFamilyId, now, ct);
            }
        }
        else
        {
            await RevokeAllUserTokensAsync(userId, now, ct);
        }

        _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog("Logout", now, actorUserId: userId, targetUserId: userId, ipAddress: ipAddress));
        await _dbContext.SaveChangesAsync(ct);
    }

    public async Task<UserProfileDto> GetCurrentUserAsync(Guid userId, CancellationToken ct)
    {
        var user = await _dbContext.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new IdentityServiceException("User was not found.", IdentityErrorKind.NotFound);

        if (!user.IsActive)
        {
            throw new IdentityServiceException("User account is inactive.", IdentityErrorKind.Unauthorized);
        }

        return await BuildUserProfileAsync(user, ct);
    }

    public async Task ChangePasswordAsync(
        Guid userId,
        ChangePasswordRequest request,
        string? ipAddress,
        CancellationToken ct)
    {
        var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new IdentityServiceException("User was not found.", IdentityErrorKind.NotFound);

        if (_passwordService.VerifyPassword(user, request.CurrentPassword) == PasswordVerificationResult.Failed)
        {
            throw new IdentityServiceException("Current password is incorrect.", IdentityErrorKind.Unauthorized);
        }

        _passwordService.ValidatePasswordPolicy(request.NewPassword, user.Email);
        user.SetPasswordHash(_passwordService.HashPassword(user, request.NewPassword));

        var now = _timeProvider.GetUtcNow();
        await RevokeAllUserTokensAsync(user.Id, now, ct);

        _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog("PasswordChanged", now, actorUserId: user.Id, targetUserId: user.Id, ipAddress: ipAddress));
        await _dbContext.SaveChangesAsync(ct);

        _authCache.InvalidateUser(user.Id);
    }

    public async Task ForgotPasswordAsync(ForgotPasswordRequest request, string? ipAddress, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email))
        {
            return;
        }

        var normalizedEmail = UserAccount.NormalizeEmail(request.Email);
        var user = await _dbContext.Users.AsNoTracking().FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, ct);
        if (user is null || !user.IsActive)
        {
            return;
        }

        var now = _timeProvider.GetUtcNow();
        var rawToken = TokenHasher.GenerateOpaqueToken();
        var expires = now.AddHours(1);

        _dbContext.PasswordResetTokens.Add(new PasswordResetToken(user.Id, TokenHasher.HashToken(rawToken), expires));
        _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog("PasswordResetRequested", now, targetUserId: user.Id, ipAddress: ipAddress));
        await _dbContext.SaveChangesAsync(ct);

        await _passwordResetNotifier.NotifyAsync(user.Email, rawToken, expires, ct);
    }

    public async Task ResetPasswordAsync(ResetPasswordRequest request, string? ipAddress, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Token))
        {
            throw new IdentityServiceException("Reset token is required.", IdentityErrorKind.Validation);
        }

        var now = _timeProvider.GetUtcNow();
        var tokenHash = TokenHasher.HashToken(request.Token);
        var resetToken = await _dbContext.PasswordResetTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

        if (resetToken is null || resetToken.IsUsed || resetToken.IsExpired(now))
        {
            throw new IdentityServiceException("Invalid or expired password reset token.", IdentityErrorKind.Validation);
        }

        var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Id == resetToken.UserId, ct)
            ?? throw new IdentityServiceException("User was not found.", IdentityErrorKind.NotFound);

        if (!user.IsActive)
        {
            throw new IdentityServiceException("User account is inactive.", IdentityErrorKind.Forbidden);
        }

        _passwordService.ValidatePasswordPolicy(request.NewPassword, user.Email);
        user.SetPasswordHash(_passwordService.HashPassword(user, request.NewPassword));
        resetToken.MarkUsed(now);

        await RevokeAllUserTokensAsync(user.Id, now, ct);
        _dbContext.SecurityAuditLogs.Add(new SecurityAuditLog("PasswordResetCompleted", now, targetUserId: user.Id, ipAddress: ipAddress));
        await _dbContext.SaveChangesAsync(ct);

        _authCache.InvalidateUser(user.Id);
    }

    private (string RawToken, RefreshToken Entity) CreateRefreshTokenEntity(
        Guid userId,
        Guid familyId,
        DateTimeOffset now,
        string? ipAddress)
    {
        var raw = TokenHasher.GenerateOpaqueToken();
        var expires = now.AddDays(_jwtOptions.RefreshTokenDays > 0 ? _jwtOptions.RefreshTokenDays : 7);
        var entity = new RefreshToken(userId, TokenHasher.HashToken(raw), familyId, expires, ipAddress);
        return (raw, entity);
    }

    private async Task RevokeTokenFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken ct)
    {
        var active = await _dbContext.RefreshTokens
            .Where(t => t.TokenFamilyId == familyId && t.RevokedAtUtc == null)
            .ToListAsync(ct);

        foreach (var token in active)
        {
            token.Revoke(now);
        }
    }

    private async Task RevokeAllUserTokensAsync(Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        var active = await _dbContext.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAtUtc == null)
            .ToListAsync(ct);

        foreach (var token in active)
        {
            token.Revoke(now);
        }
    }

    private async Task<UserProfileDto> BuildUserProfileAsync(UserAccount user, CancellationToken ct)
    {
        var roles = await (from ur in _dbContext.UserRoles.AsNoTracking()
                           join r in _dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
                           where ur.UserId == user.Id && r.IsActive
                           orderby r.Name
                           select r.Name)
            .ToListAsync(ct);

        var permissions = await (from ur in _dbContext.UserRoles.AsNoTracking()
                                 join r in _dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
                                 join rp in _dbContext.RolePermissions.AsNoTracking() on r.Id equals rp.RoleId
                                 join p in _dbContext.Permissions.AsNoTracking() on rp.PermissionId equals p.Id
                                 where ur.UserId == user.Id && r.IsActive && !p.IsObsolete
                                 orderby p.Code
                                 select p.Code)
            .Distinct()
            .ToListAsync(ct);

        return new UserProfileDto(user.Id, user.Email, user.DisplayName, user.IsActive, roles, permissions);
    }

    private static bool IsRetryableConcurrency(Exception ex)
    {
        if (ex is DbUpdateConcurrencyException)
        {
            return true;
        }

        if (ex is DbUpdateException dbEx)
        {
            if (dbEx.InnerException is PostgresException pgEx)
            {
                return pgEx.SqlState is PostgresErrorCodes.SerializationFailure
                    or PostgresErrorCodes.DeadlockDetected
                    or PostgresErrorCodes.UniqueViolation;
            }

            if (dbEx.InnerException is SqliteException sqliteEx)
            {
                return sqliteEx.SqliteErrorCode is 5 or 6
                    || (sqliteEx.SqliteErrorCode == 19 && sqliteEx.SqliteExtendedErrorCode is 2067 or 1555);
            }
        }

        return false;
    }
}
