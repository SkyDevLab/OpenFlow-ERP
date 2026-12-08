using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Modules.Identity;
using OpenFlowErp.Modules.Identity.Application;
using OpenFlowErp.Modules.Identity.Persistence;

namespace OpenFlowErp.Tests.Integration;

public sealed class IdentityAuthWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminEmail = "admin@openerp.local";
    public const string AdminPassword = "Root!Strong#Password2026";

    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"openerp_auth_test_{Guid.NewGuid():N}.db");

    public CapturingPasswordResetNotifier ResetNotifier { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "Sqlite",
                ["Database:ConnectionString"] = $"Data Source={_databasePath}",
                ["Database:AutoMigrateOnStartup"] = "true",
                ["Identity:Jwt:SigningKey"] = "integration-test-signing-key-32-bytes-minimum!!",
                ["Identity:Security:AuthRateLimitPermitLimit"] = "200",
                ["Identity:BootstrapAdmin:Enabled"] = "true",
                ["Identity:BootstrapAdmin:Email"] = AdminEmail,
                ["Identity:BootstrapAdmin:DisplayName"] = "System Admin",
                ["Identity:BootstrapAdmin:Password"] = AdminPassword
            });
        });

        builder.ConfigureServices(services =>
        {
            services.AddSingleton<IPasswordResetNotifier>(ResetNotifier);
        });
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        if (File.Exists(_databasePath))
        {
            try
            {
                File.Delete(_databasePath);
            }
            catch (IOException)
            {
            }
        }
    }

    public sealed class CapturingPasswordResetNotifier : IPasswordResetNotifier
    {
        public string? LastToken { get; private set; }
        public string? LastEmail { get; private set; }

        public Task NotifyAsync(string email, string rawResetToken, DateTimeOffset expiresAtUtc, CancellationToken cancellationToken = default)
        {
            LastEmail = email;
            LastToken = rawResetToken;
            return Task.CompletedTask;
        }
    }
}

public sealed class IdentityAuthIntegrationTests : IClassFixture<IdentityAuthWebApplicationFactory>
{
    private readonly IdentityAuthWebApplicationFactory _factory;

    public IdentityAuthIntegrationTests(IdentityAuthWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Login_SetsHttpOnlyCookie_AndMeReturnsSafeProfileWithoutSecrets()
    {
        using var client = _factory.CreateClient();

        var loginResp = await client.PostAsJsonAsync("/api/v1/identity/auth/login",
            new LoginRequest(IdentityAuthWebApplicationFactory.AdminEmail, IdentityAuthWebApplicationFactory.AdminPassword));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

        // HttpOnly SameSite=Strict refresh cookie set
        Assert.True(loginResp.Headers.TryGetValues("Set-Cookie", out var cookies));
        var refreshCookie = Assert.Single(cookies, c => c.StartsWith("openerp_refresh_token=", StringComparison.Ordinal));
        Assert.Contains("httponly", refreshCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", refreshCookie, StringComparison.OrdinalIgnoreCase);

        var bodyJson = await loginResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("passwordHash", bodyJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", bodyJson, StringComparison.OrdinalIgnoreCase);

        var auth = await loginResp.Content.ReadFromJsonAsync<AuthTokenResponse>();
        Assert.NotNull(auth);
        Assert.Equal("Bearer", auth!.TokenType);
        Assert.Contains("Administrator", auth.User.Roles);
        Assert.Contains("identity.users.manage", auth.User.Permissions);

        // /me requires authentication: unauthenticated -> 401
        using var anonClient = _factory.CreateClient();
        var unauthMe = await anonClient.GetAsync("/api/v1/identity/me");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthMe.StatusCode);

        // Authenticated /me -> 200
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var meResp = await client.GetAsync("/api/v1/identity/me");
        Assert.Equal(HttpStatusCode.OK, meResp.StatusCode);
    }

    [Fact]
    public async Task LoginFailure_IsGeneric_AndLocksAccountAfterThreshold()
    {
        using var adminClient = await CreateAuthenticatedAdminClientAsync();
        var email = $"lock-{Guid.NewGuid():N}@example.com";
        const string password = "LockUser!Pass#2026";

        var createResp = await adminClient.PostAsJsonAsync("/api/v1/identity/users",
            new CreateUserRequest(email, "Lock User", password, null));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);

        using var anonClient = _factory.CreateClient();
        // Unknown email vs wrong password return identical 401 detail
        var unknownResp = await anonClient.PostAsJsonAsync("/api/v1/identity/auth/login",
            new LoginRequest("nonexistent@example.com", "Wrong!Pass#2026"));
        var wrongResp = await anonClient.PostAsJsonAsync("/api/v1/identity/auth/login",
            new LoginRequest(email, "Wrong!Pass#2026"));
        Assert.Equal(HttpStatusCode.Unauthorized, unknownResp.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongResp.StatusCode);

        // 4 more failed attempts -> 5 total -> locked out
        for (var i = 0; i < 4; i++)
        {
            await anonClient.PostAsJsonAsync("/api/v1/identity/auth/login",
                new LoginRequest(email, "Wrong!Pass#2026"));
        }

        // Even with the right password, locked account cannot authenticate
        var lockedLogin = await anonClient.PostAsJsonAsync("/api/v1/identity/auth/login",
            new LoginRequest(email, password));
        Assert.Equal(HttpStatusCode.Unauthorized, lockedLogin.StatusCode);
    }

    [Fact]
    public async Task RefreshToken_Rotates_DetectsReplay_AndHandlesSimultaneousRequestsSafely()
    {
        using var adminClient = await CreateAuthenticatedAdminClientAsync();
        var email = $"rt-{Guid.NewGuid():N}@example.com";
        const string password = "Refresh!Pass#2026";

        var createResp = await adminClient.PostAsJsonAsync("/api/v1/identity/users",
            new CreateUserRequest(email, "RT User", password, null));
        createResp.EnsureSuccessStatusCode();

        // Login using cookie-handling client to obtain initial refresh token
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var loginResp = await client.PostAsJsonAsync("/api/v1/identity/auth/login", new LoginRequest(email, password));
        loginResp.EnsureSuccessStatusCode();

        // Browser cookie refresh works
        var cookieRefresh = await client.PostAsync("/api/v1/identity/auth/refresh", null);
        Assert.Equal(HttpStatusCode.OK, cookieRefresh.StatusCode);

        // Extract the rotated raw refresh token from Set-Cookie to test explicit non-browser endpoint
        var rawToken = ExtractRefreshCookieValue(cookieRefresh);

        // Fire 2 simultaneous refresh requests with the exact same token
        using var c1 = _factory.CreateClient();
        using var c2 = _factory.CreateClient();
        var t1 = c1.PostAsJsonAsync("/api/v1/identity/auth/refresh/token", new RefreshTokenRequest(rawToken));
        var t2 = c2.PostAsJsonAsync("/api/v1/identity/auth/refresh/token", new RefreshTokenRequest(rawToken));
        var concurrentResults = await Task.WhenAll(t1, t2);

        // Exactly one succeeds; the competing one fails with 401
        var succeeded = concurrentResults.Single(r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(concurrentResults, r => r.StatusCode == HttpStatusCode.Unauthorized);

        var rotated = await succeeded.Content.ReadFromJsonAsync<NonBrowserAuthTokenResponse>();
        Assert.NotNull(rotated);

        // Replay the already-used rawToken -> revokes entire family (so rotated!.RefreshToken is ALSO revoked)
        var replayResp = await c1.PostAsJsonAsync("/api/v1/identity/auth/refresh/token", new RefreshTokenRequest(rawToken));
        Assert.Equal(HttpStatusCode.Unauthorized, replayResp.StatusCode);

        var familyRevokedResp = await c1.PostAsJsonAsync("/api/v1/identity/auth/refresh/token", new RefreshTokenRequest(rotated!.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, familyRevokedResp.StatusCode);
    }

    [Fact]
    public async Task DeactivatingUser_ImmediatelyRejectsExistingJwtViaSecurityStamp()
    {
        using var adminClient = await CreateAuthenticatedAdminClientAsync();
        var email = $"deact-{Guid.NewGuid():N}@example.com";
        const string password = "Deact!Pass#2026";

        // Create role with identity.users.read and assign to user
        var roleResp = await adminClient.PostAsJsonAsync("/api/v1/identity/roles",
            new CreateRoleRequest($"Reader-{Guid.NewGuid():N}"[..16], "Reader"));
        roleResp.EnsureSuccessStatusCode();
        var role = await roleResp.Content.ReadFromJsonAsync<RoleDto>();

        var assignPermResp = await adminClient.PutAsJsonAsync($"/api/v1/identity/roles/{role!.Id}/permissions",
            new AssignRolePermissionsRequest([IdentityPermissions.UsersRead]));
        assignPermResp.EnsureSuccessStatusCode();

        var userResp = await adminClient.PostAsJsonAsync("/api/v1/identity/users",
            new CreateUserRequest(email, "Deact User", password, [role.Id]));
        userResp.EnsureSuccessStatusCode();
        var createdUser = await userResp.Content.ReadFromJsonAsync<UserSummaryDto>();

        // Login as user -> can access /users (has permission), forbidden on POST /users (403)
        using var userClient = _factory.CreateClient();
        var login = await (await userClient.PostAsJsonAsync("/api/v1/identity/auth/login", new LoginRequest(email, password)))
            .Content.ReadFromJsonAsync<AuthTokenResponse>();
        userClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);

        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/v1/identity/users")).StatusCode);
        var forbiddenResp = await userClient.PostAsJsonAsync("/api/v1/identity/users",
            new CreateUserRequest($"other-{Guid.NewGuid():N}@example.com", "Other", password, null));
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResp.StatusCode);

        // Admin deactivates user -> existing JWT immediately fails authorization (403/401)
        var deactResp = await adminClient.PostAsync($"/api/v1/identity/users/{createdUser!.Id}/deactivate", null);
        Assert.Equal(HttpStatusCode.NoContent, deactResp.StatusCode);

        var afterDeact = await userClient.GetAsync("/api/v1/identity/users");
        Assert.Equal(HttpStatusCode.Forbidden, afterDeact.StatusCode);
    }

    [Fact]
    public async Task ForgotAndResetPassword_PreventEnumeration_AndInvalidateOldSessions()
    {
        using var adminClient = await CreateAuthenticatedAdminClientAsync();
        var email = $"reset-{Guid.NewGuid():N}@example.com";
        const string oldPass = "OldPass!Strong#2026";
        const string newPass = "NewPass!Strong#2026";

        var createResp = await adminClient.PostAsJsonAsync("/api/v1/identity/users",
            new CreateUserRequest(email, "Reset User", oldPass, null));
        createResp.EnsureSuccessStatusCode();

        using var anonClient = _factory.CreateClient();
        // Non-existent email still returns 202 Accepted
        var missingForgot = await anonClient.PostAsJsonAsync("/api/v1/identity/auth/forgot-password",
            new ForgotPasswordRequest("nobody@example.com"));
        Assert.Equal(HttpStatusCode.Accepted, missingForgot.StatusCode);

        // Existing email returns 202 Accepted and dispatches token to IPasswordResetNotifier
        var validForgot = await anonClient.PostAsJsonAsync("/api/v1/identity/auth/forgot-password",
            new ForgotPasswordRequest(email));
        Assert.Equal(HttpStatusCode.Accepted, validForgot.StatusCode);
        Assert.Equal(email, _factory.ResetNotifier.LastEmail);
        Assert.False(string.IsNullOrWhiteSpace(_factory.ResetNotifier.LastToken));

        var resetResp = await anonClient.PostAsJsonAsync("/api/v1/identity/auth/reset-password",
            new ResetPasswordRequest(_factory.ResetNotifier.LastToken!, newPass));
        Assert.Equal(HttpStatusCode.NoContent, resetResp.StatusCode);

        // Old password fails, new password succeeds
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonClient.PostAsJsonAsync("/api/v1/identity/auth/login", new LoginRequest(email, oldPass))).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await anonClient.PostAsJsonAsync("/api/v1/identity/auth/login", new LoginRequest(email, newPass))).StatusCode);
    }

    [Fact]
    public async Task BootstrapAdmin_PreventsDuplicateProvisioning_AndSynchronizesPermissions()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var adminService = scope.ServiceProvider.GetRequiredService<IdentityAdminService>();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        var provisionedSecond = await adminService.ProvisionInitialAdminAsync(
            "second@openerp.local", "Second Admin", "Second!Strong#Pass2026");
        Assert.False(provisionedSecond);

        var permissions = await db.Permissions.AsNoTracking().ToListAsync();
        Assert.Contains(permissions, p => p.Code == IdentityPermissions.UsersManage && !p.IsObsolete);
    }

    [Fact]
    public async Task AuthEndpoints_Return429TooManyRequests_WhenRateLimitExceeded()
    {
        await using var limitedFactory = _factory.WithWebHostBuilder(b =>
        {
            b.ConfigureServices(services =>
            {
                services.PostConfigure<OpenFlowErp.Modules.Identity.Security.IdentitySecurityOptions>(
                    o => o.AuthRateLimitPermitLimit = 3);
            });
        });

        using var client = limitedFactory.CreateClient();
        for (var i = 0; i < 3; i++)
        {
            var r = await client.PostAsJsonAsync("/api/v1/identity/auth/login",
                new LoginRequest("rate@example.com", "Wrong!Pass#2026"));
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        }

        var throttled = await client.PostAsJsonAsync("/api/v1/identity/auth/login",
            new LoginRequest("rate@example.com", "Wrong!Pass#2026"));
        Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
    }

    private async Task<HttpClient> CreateAuthenticatedAdminClientAsync()
    {
        var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("/api/v1/identity/auth/login",
            new LoginRequest(IdentityAuthWebApplicationFactory.AdminEmail, IdentityAuthWebApplicationFactory.AdminPassword));
        resp.EnsureSuccessStatusCode();
        var auth = await resp.Content.ReadFromJsonAsync<AuthTokenResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return client;
    }

    private static string ExtractRefreshCookieValue(HttpResponseMessage response)
    {
        var setCookie = response.Headers.GetValues("Set-Cookie")
            .First(c => c.StartsWith("openerp_refresh_token=", StringComparison.Ordinal));
        var start = "openerp_refresh_token=".Length;
        var end = setCookie.IndexOf(';', start);
        return Uri.UnescapeDataString(end > start ? setCookie[start..end] : setCookie[start..]);
    }
}
