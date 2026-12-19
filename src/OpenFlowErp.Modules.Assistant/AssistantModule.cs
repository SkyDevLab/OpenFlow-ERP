using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenFlowErp.Core.Security;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Modules.Assistant.Application;
using OpenFlowErp.Modules.Assistant.Endpoints;

namespace OpenFlowErp.Modules.Assistant;

public sealed class AssistantModule : IWebModule, IPermissionProvider
{
    internal const string AssistantRateLimitPolicy = "assistant-query";
    public string Name => AssistantPermissions.ModuleName;

    public string DisplayName => "AI Assistant";

    public Version Version => new(0, 1, 0);

    public string ModuleName => Name;

    public IReadOnlyCollection<PermissionDefinition> GetPermissions() => AssistantPermissions.All;

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<AssistantOptions>(configuration.GetSection(AssistantOptions.SectionName));

        services.AddHttpClient<LocalNlpQueryProvider>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<AssistantOptions>>().Value;
            var timeoutSeconds = Math.Clamp(options.RequestTimeoutSeconds, 1, 120);
            client.Timeout = TimeSpan.FromSeconds(timeoutSeconds + 2);
        });

        services.AddScoped<ModuleKnowledgeRegistry>();
        services.AddScoped<RuleBasedQueryProvider>();
        services.AddScoped<QueryPlanValidator>();
        services.AddScoped<AssistantOrchestrator>();

        services.AddRateLimiter(options =>
        {
            options.AddPolicy(AssistantRateLimitPolicy, httpContext =>
            {
                var partitionKey = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? httpContext.Connection.RemoteIpAddress?.ToString()
                    ?? "anonymous";
                return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 30,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
            });
        });
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapAssistantEndpoints();
    }
}
