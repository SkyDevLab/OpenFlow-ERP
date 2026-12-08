namespace OpenFlowErp.Modules.Identity.Application;

public enum IdentityErrorKind
{
    Validation = 0,
    Unauthorized = 1,
    Forbidden = 2,
    NotFound = 3,
    Conflict = 4,
    Locked = 5
}

public sealed class IdentityServiceException : Exception
{
    public IdentityServiceException(string message, IdentityErrorKind kind = IdentityErrorKind.Validation)
        : base(message)
    {
        Kind = kind;
    }

    public IdentityErrorKind Kind { get; }
}

public sealed record LoginRequest(string Email, string Password);

public sealed record RefreshTokenRequest(string RefreshToken);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record ForgotPasswordRequest(string Email);

public sealed record ResetPasswordRequest(string Token, string NewPassword);

public sealed record AuthTokenResponse(
    string AccessToken,
    DateTimeOffset ExpiresAtUtc,
    string TokenType,
    UserProfileDto User);

public sealed record NonBrowserAuthTokenResponse(
    string AccessToken,
    DateTimeOffset ExpiresAtUtc,
    string TokenType,
    string RefreshToken,
    DateTimeOffset RefreshExpiresAtUtc,
    UserProfileDto User);

public sealed record AuthIssueResult(
    string AccessToken,
    DateTimeOffset AccessExpiresAtUtc,
    string RawRefreshToken,
    DateTimeOffset RefreshExpiresAtUtc,
    UserProfileDto User);

public sealed record UserProfileDto(
    Guid Id,
    string Email,
    string DisplayName,
    bool IsActive,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions);

public sealed record UserSummaryDto(
    Guid Id,
    string Email,
    string DisplayName,
    bool IsActive,
    DateTimeOffset? LastLoginAtUtc,
    DateTimeOffset CreatedAtUtc);

public sealed record CreateUserRequest(string Email, string DisplayName, string Password, IReadOnlyList<Guid>? RoleIds);

public sealed record UpdateUserRequest(string DisplayName);

public sealed record AssignUserRolesRequest(IReadOnlyList<Guid> RoleIds);

public sealed record RoleDto(
    Guid Id,
    string Name,
    string? Description,
    bool IsSystemRole,
    bool IsActive,
    IReadOnlyList<string> Permissions);

public sealed record CreateRoleRequest(string Name, string? Description);

public sealed record UpdateRoleRequest(string Name, string? Description);

public sealed record AssignRolePermissionsRequest(IReadOnlyList<string> PermissionCodes);

public sealed record PermissionDto(
    Guid Id,
    string Code,
    string ModuleName,
    string DisplayName,
    string Description,
    bool IsObsolete);
