using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OpenFlowErp.Core.Security;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Identity.Application;
using OpenFlowErp.Modules.Identity.Endpoints;
using OpenFlowErp.Modules.Identity.Persistence;
using OpenFlowErp.Modules.Identity.Security;

namespace OpenFlowErp.Modules.Identity;

/// <summary>
/// Identity module registration, authentication/authorization setup, and endpoint configuration.
/// </summary>
public sealed class IdentityModule : IWebModule, IPermissionProvider
{
    public string Name => IdentityPermissions.ModuleName;

    public string DisplayName => "Identity & Access";

    public Version Version => new(0, 2, 0);

    public string ModuleName => Name;

    public IReadOnlyCollection<PermissionDefinition> GetPermissions() => IdentityPermissions.All;

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<IdentityDbContext, SqliteIdentityDbContext, PostgresIdentityDbContext>(
            configuration,
            IdentityDbContext.SchemaName);

        services.Configure<IdentityJwtOptions>(configuration.GetSection(IdentityJwtOptions.SectionName));
        services.Configure<IdentitySecurityOptions>(configuration.GetSection(IdentitySecurityOptions.SectionName));
        services.Configure<IdentityBootstrapOptions>(configuration.GetSection(IdentityBootstrapOptions.SectionName));

        services.AddMemoryCache();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<JwtSigningKeyProvider>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddSingleton<IPasswordService, Pbkdf2PasswordService>();
        services.TryAddSingleton<IPasswordResetNotifier, DefaultPasswordResetNotifier>();

        services.AddScoped<IdentityPermissionSynchronizer>();
        services.AddScoped<IdentityPermissionChecker>();
        services.AddScoped<IPermissionChecker>(sp => sp.GetRequiredService<IdentityPermissionChecker>());
        services.AddScoped<IUserAuthorizationCache>(sp => sp.GetRequiredService<IdentityPermissionChecker>());
        services.AddScoped<IdentityAuthService>();
        services.AddScoped<IdentityAdminService>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IJwtTokenService>((options, jwtService) =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = jwtService.GetValidationParameters();
            });

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        });

        services.AddOptions<RateLimiterOptions>()
            .Configure<IOptions<IdentitySecurityOptions>>((options, securityOptions) =>
            {
                var permitLimit = securityOptions.Value.AuthRateLimitPermitLimit > 0
                    ? securityOptions.Value.AuthRateLimitPermitLimit
                    : 20;

                options.AddPolicy(IdentityEndpoints.AuthRateLimitPolicy, httpContext =>
                {
                    var key = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                    return RateLimitPartition.GetFixedWindowLimiter(
                        key,
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = permitLimit,
                            Window = TimeSpan.FromMinutes(1),
                            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                            QueueLimit = 0
                        });
                });
            });
    }

    public void ConfigureMiddleware(IApplicationBuilder app)
    {
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapIdentityEndpoints();
    }

    public async Task InitializeAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken = default)
    {
        // Eagerly resolve JwtSigningKeyProvider so missing/weak production signing keys fail fast at startup.
        _ = serviceProvider.GetRequiredService<JwtSigningKeyProvider>();

        var dbContext = serviceProvider.GetRequiredService<IdentityDbContext>();
        if ((await dbContext.Database.GetPendingMigrationsAsync(cancellationToken)).Any())
        {
            return;
        }

        var synchronizer = serviceProvider.GetRequiredService<IdentityPermissionSynchronizer>();
        await synchronizer.SynchronizeAsync(cancellationToken);

        var bootstrap = serviceProvider.GetRequiredService<IOptions<IdentityBootstrapOptions>>().Value;
        if (bootstrap.Enabled)
        {
            if (string.IsNullOrWhiteSpace(bootstrap.Email) || string.IsNullOrWhiteSpace(bootstrap.Password))
            {
                throw new InvalidOperationException(
                    $"'{IdentityBootstrapOptions.SectionName}:Enabled' is true, so Email and Password must be configured.");
            }

            var adminService = serviceProvider.GetRequiredService<IdentityAdminService>();
            await adminService.ProvisionInitialAdminAsync(
                bootstrap.Email,
                bootstrap.DisplayName,
                bootstrap.Password,
                cancellationToken);
        }
    }
}
