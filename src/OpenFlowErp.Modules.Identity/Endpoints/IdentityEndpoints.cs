using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Identity.Application;
using OpenFlowErp.Modules.Identity.Security;

namespace OpenFlowErp.Modules.Identity.Endpoints;

internal static class IdentityEndpoints
{
    public const string AuthRateLimitPolicy = "identity-auth";

    public static void MapIdentityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/identity")
            .WithTags("Identity");

        group.MapGet("/status", () => Results.Ok(new
        {
            module = "identity",
            displayName = "Identity & Access",
            version = "0.2.0",
            status = "AuthenticationAndRbacReady"
        }))
        .WithName("GetIdentityModuleStatus")
        .WithSummary("Returns the Identity module status.");

        MapAuthEndpoints(group);
        MapSelfServiceEndpoints(group);
        MapUserManagementEndpoints(group);
        MapRoleAndPermissionEndpoints(group);
    }

    private static void MapAuthEndpoints(RouteGroupBuilder group)
    {
        group.MapPost("/auth/login", (
            HttpContext httpContext,
            LoginRequest request,
            IdentityAuthService authService,
            IOptions<IdentitySecurityOptions> securityOptions,
            IHostEnvironment environment,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var issued = await authService.LoginAsync(request, GetClientIp(httpContext), ct);
                SetRefreshCookie(httpContext, issued.RawRefreshToken, issued.RefreshExpiresAtUtc, securityOptions.Value, environment);

                return Results.Ok(new AuthTokenResponse(
                    issued.AccessToken,
                    issued.AccessExpiresAtUtc,
                    "Bearer",
                    issued.User));
            }))
            .AllowAnonymous()
            .RequireRateLimiting(AuthRateLimitPolicy);

        // Browser cookie-based refresh endpoint
        group.MapPost("/auth/refresh", (
            HttpContext httpContext,
            IdentityAuthService authService,
            IOptions<IdentitySecurityOptions> securityOptions,
            IHostEnvironment environment,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var cookieName = securityOptions.Value.RefreshCookieName;
                var rawRefresh = httpContext.Request.Cookies.TryGetValue(cookieName, out var value)
                    ? value
                    : string.Empty;

                var issued = await authService.RefreshAsync(rawRefresh, GetClientIp(httpContext), ct);
                SetRefreshCookie(httpContext, issued.RawRefreshToken, issued.RefreshExpiresAtUtc, securityOptions.Value, environment);

                return Results.Ok(new AuthTokenResponse(
                    issued.AccessToken,
                    issued.AccessExpiresAtUtc,
                    "Bearer",
                    issued.User));
            }))
            .AllowAnonymous()
            .RequireRateLimiting(AuthRateLimitPolicy);

        // Explicit opt-in non-browser JSON refresh endpoint
        group.MapPost("/auth/refresh/token", (
            HttpContext httpContext,
            RefreshTokenRequest request,
            IdentityAuthService authService,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var issued = await authService.RefreshAsync(request.RefreshToken, GetClientIp(httpContext), ct);

                return Results.Ok(new NonBrowserAuthTokenResponse(
                    issued.AccessToken,
                    issued.AccessExpiresAtUtc,
                    "Bearer",
                    issued.RawRefreshToken,
                    issued.RefreshExpiresAtUtc,
                    issued.User));
            }))
            .AllowAnonymous()
            .RequireRateLimiting(AuthRateLimitPolicy);

        group.MapPost("/auth/logout", (
            HttpContext httpContext,
            IdentityAuthService authService,
            IOptions<IdentitySecurityOptions> securityOptions,
            IHostEnvironment environment,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var userId = GetRequiredUserId(httpContext.User);
                var cookieName = securityOptions.Value.RefreshCookieName;
                httpContext.Request.Cookies.TryGetValue(cookieName, out var rawRefresh);

                await authService.LogoutAsync(userId, rawRefresh, GetClientIp(httpContext), ct);
                ClearRefreshCookie(httpContext, securityOptions.Value, environment);

                return Results.NoContent();
            }))
            .RequireAuthorization();

        group.MapPost("/auth/forgot-password", (
            HttpContext httpContext,
            ForgotPasswordRequest request,
            IdentityAuthService authService,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                await authService.ForgotPasswordAsync(request, GetClientIp(httpContext), ct);
                return Results.Accepted();
            }))
            .AllowAnonymous()
            .RequireRateLimiting(AuthRateLimitPolicy);

        group.MapPost("/auth/reset-password", (
            HttpContext httpContext,
            ResetPasswordRequest request,
            IdentityAuthService authService,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                await authService.ResetPasswordAsync(request, GetClientIp(httpContext), ct);
                return Results.NoContent();
            }))
            .AllowAnonymous()
            .RequireRateLimiting(AuthRateLimitPolicy);
    }

    private static void MapSelfServiceEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/me", (
            HttpContext httpContext,
            IdentityAuthService authService,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var userId = GetRequiredUserId(httpContext.User);
                return Results.Ok(await authService.GetCurrentUserAsync(userId, ct));
            }))
            .RequireAuthorization();

        group.MapPost("/me/change-password", (
            HttpContext httpContext,
            ChangePasswordRequest request,
            IdentityAuthService authService,
            IOptions<IdentitySecurityOptions> securityOptions,
            IHostEnvironment environment,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var userId = GetRequiredUserId(httpContext.User);
                await authService.ChangePasswordAsync(userId, request, GetClientIp(httpContext), ct);
                ClearRefreshCookie(httpContext, securityOptions.Value, environment);
                return Results.NoContent();
            }))
            .RequireAuthorization();
    }

    private static void MapUserManagementEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/users", async (IdentityAdminService adminService, CancellationToken ct) =>
            Results.Ok(await adminService.GetUsersAsync(ct)))
            .RequirePermission(IdentityPermissions.UsersRead);

        group.MapGet("/users/{id:guid}", async (Guid id, IdentityAdminService adminService, CancellationToken ct) =>
        {
            var user = await adminService.GetUserByIdAsync(id, ct);
            return user is null ? Results.NotFound() : Results.Ok(user);
        })
        .RequirePermission(IdentityPermissions.UsersRead);

        group.MapPost("/users", (
            HttpContext httpContext,
            CreateUserRequest request,
            IdentityAdminService adminService,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var actorId = GetRequiredUserId(httpContext.User);
                var created = await adminService.CreateUserAsync(request, actorId, GetClientIp(httpContext), ct);
                return Results.Created($"/api/v1/identity/users/{created.Id}", created);
            }))
            .RequirePermission(IdentityPermissions.UsersManage);

        group.MapPut("/users/{id:guid}", (
            Guid id,
            HttpContext httpContext,
            UpdateUserRequest request,
            IdentityAdminService adminService,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var actorId = GetRequiredUserId(httpContext.User);
                return Results.Ok(await adminService.UpdateUserAsync(id, request, actorId, GetClientIp(httpContext), ct));
            }))
            .RequirePermission(IdentityPermissions.UsersManage);

        group.MapPost("/users/{id:guid}/activate", (
            Guid id,
            HttpContext httpContext,
            IdentityAdminService adminService,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var actorId = GetRequiredUserId(httpContext.User);
                await adminService.ActivateUserAsync(id, actorId, GetClientIp(httpContext), ct);
                return Results.NoContent();
            }))
            .RequirePermission(IdentityPermissions.UsersManage);

        group.MapPost("/users/{id:guid}/deactivate", (
            Guid id,
            HttpContext httpContext,
            IdentityAdminService adminService,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var actorId = GetRequiredUserId(httpContext.User);
                await adminService.DeactivateUserAsync(id, actorId, GetClientIp(httpContext), ct);
                return Results.NoContent();
            }))
            .RequirePermission(IdentityPermissions.UsersManage);

        group.MapPut("/users/{id:guid}/roles", (
            Guid id,
            HttpContext httpContext,
            AssignUserRolesRequest request,
            IdentityAdminService adminService,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var actorId = GetRequiredUserId(httpContext.User);
                await adminService.AssignUserRolesAsync(id, request, actorId, GetClientIp(httpContext), ct);
                return Results.NoContent();
            }))
            .RequirePermission(IdentityPermissions.RolesAssign);
    }

    private static void MapRoleAndPermissionEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/roles", async (IdentityAdminService adminService, CancellationToken ct) =>
            Results.Ok(await adminService.GetRolesAsync(ct)))
            .RequirePermission(IdentityPermissions.RolesRead);

        group.MapPost("/roles", (
            HttpContext httpContext,
            CreateRoleRequest request,
            IdentityAdminService adminService,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var actorId = GetRequiredUserId(httpContext.User);
                var created = await adminService.CreateRoleAsync(request, actorId, GetClientIp(httpContext), ct);
                return Results.Created($"/api/v1/identity/roles/{created.Id}", created);
            }))
            .RequirePermission(IdentityPermissions.RolesManage);

        group.MapPut("/roles/{id:guid}", (
            Guid id,
            HttpContext httpContext,
            UpdateRoleRequest request,
            IdentityAdminService adminService,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var actorId = GetRequiredUserId(httpContext.User);
                return Results.Ok(await adminService.UpdateRoleAsync(id, request, actorId, GetClientIp(httpContext), ct));
            }))
            .RequirePermission(IdentityPermissions.RolesManage);

        group.MapPut("/roles/{id:guid}/permissions", (
            Guid id,
            HttpContext httpContext,
            AssignRolePermissionsRequest request,
            IdentityAdminService adminService,
            CancellationToken ct) =>
            ExecuteAsync(async () =>
            {
                var actorId = GetRequiredUserId(httpContext.User);
                await adminService.AssignRolePermissionsAsync(id, request, actorId, GetClientIp(httpContext), ct);
                return Results.NoContent();
            }))
            .RequirePermission(IdentityPermissions.RolesManage);

        group.MapGet("/permissions", async (
            IdentityAdminService adminService,
            bool includeObsolete = false,
            CancellationToken ct = default) =>
            Results.Ok(await adminService.GetPermissionsAsync(includeObsolete, ct)))
            .RequirePermission(IdentityPermissions.RolesRead);
    }

    private static Guid GetRequiredUserId(ClaimsPrincipal user)
    {
        var value = user.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? user.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!Guid.TryParse(value, out var userId))
        {
            throw new IdentityServiceException("Authenticated user identifier is missing.", IdentityErrorKind.Unauthorized);
        }

        return userId;
    }

    private static string? GetClientIp(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString();

    private static void SetRefreshCookie(
        HttpContext httpContext,
        string rawRefreshToken,
        DateTimeOffset expiresAtUtc,
        IdentitySecurityOptions options,
        IHostEnvironment environment)
    {
        httpContext.Response.Cookies.Append(options.RefreshCookieName, rawRefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = !environment.IsDevelopment(),
            SameSite = SameSiteMode.Strict,
            Path = "/api/v1/identity/auth",
            Expires = expiresAtUtc
        });
    }

    private static void ClearRefreshCookie(
        HttpContext httpContext,
        IdentitySecurityOptions options,
        IHostEnvironment environment)
    {
        httpContext.Response.Cookies.Delete(options.RefreshCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = !environment.IsDevelopment(),
            SameSite = SameSiteMode.Strict,
            Path = "/api/v1/identity/auth"
        });
    }

    private static async Task<IResult> ExecuteAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (IdentityServiceException ex)
        {
            var statusCode = ex.Kind switch
            {
                IdentityErrorKind.Unauthorized => StatusCodes.Status401Unauthorized,
                IdentityErrorKind.Forbidden => StatusCodes.Status403Forbidden,
                IdentityErrorKind.NotFound => StatusCodes.Status404NotFound,
                IdentityErrorKind.Conflict => StatusCodes.Status409Conflict,
                IdentityErrorKind.Locked => StatusCodes.Status423Locked,
                _ => StatusCodes.Status400BadRequest
            };

            return Results.Problem(statusCode: statusCode, title: ex.Kind.ToString(), detail: ex.Message);
        }
        catch (Domain.IdentityDomainException ex)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Validation",
                detail: ex.Message);
        }
    }
}
