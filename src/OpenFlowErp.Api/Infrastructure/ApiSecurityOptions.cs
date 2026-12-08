using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

namespace OpenFlowErp.Api.Infrastructure;

public sealed class ApiCorsOptions
{
    public const string SectionName = "Cors";

    public string[] AllowedOrigins { get; set; } = [];
}

public sealed class ReverseProxyOptions
{
    public const string SectionName = "ReverseProxy";

    public bool UseForwardedHeaders { get; set; }

    public string[] KnownProxies { get; set; } = [];

    public string[] KnownNetworks { get; set; } = [];
}

public sealed class ApiHostingSecurityOptions
{
    public const string SectionName = "Security";

    public bool RequireHttpsRedirection { get; set; } = true;
}

public static class ApiSecurityExtensions
{
    public const string CorsPolicyName = "OpenFlowErpCors";

    public static IServiceCollection AddApiSecurityHardening(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<ApiCorsOptions>(configuration.GetSection(ApiCorsOptions.SectionName));
        services.Configure<ReverseProxyOptions>(configuration.GetSection(ReverseProxyOptions.SectionName));
        services.Configure<ApiHostingSecurityOptions>(configuration.GetSection(ApiHostingSecurityOptions.SectionName));

        services.AddCors();
        services.AddOptions<Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions>()
            .Configure<IOptions<ApiCorsOptions>>((cors, apiCors) =>
            {
                var origins = apiCors.Value.AllowedOrigins
                    .Where(o => !string.IsNullOrWhiteSpace(o))
                    .Select(o => o.Trim().TrimEnd('/'))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                if (origins.Any(o => o == "*"))
                {
                    throw new InvalidOperationException(
                        "CORS wildcard '*' cannot be combined with credentialed requests. " +
                        "Configure explicit origins in 'Cors:AllowedOrigins'.");
                }

                cors.AddPolicy(CorsPolicyName, policy =>
                {
                    if (origins.Length > 0)
                    {
                        policy.WithOrigins(origins)
                            .AllowAnyHeader()
                            .AllowAnyMethod()
                            .AllowCredentials();
                    }
                });
            });

        services.AddOptions<ForwardedHeadersOptions>()
            .Configure<IOptions<ReverseProxyOptions>, IHostEnvironment>((opts, proxyOpts, env) =>
            {
                var cfg = proxyOpts.Value;
                if (!cfg.UseForwardedHeaders)
                {
                    return;
                }

                opts.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                opts.KnownProxies.Clear();
                opts.KnownIPNetworks.Clear();

                foreach (var proxy in cfg.KnownProxies)
                {
                    if (!IPAddress.TryParse(proxy, out var ip))
                    {
                        throw new InvalidOperationException($"Invalid IP address '{proxy}' in 'ReverseProxy:KnownProxies'.");
                    }

                    opts.KnownProxies.Add(ip);
                }

                foreach (var cidr in cfg.KnownNetworks)
                {
                    if (!System.Net.IPNetwork.TryParse(cidr, out var network))
                    {
                        throw new InvalidOperationException($"Invalid CIDR network '{cidr}' in 'ReverseProxy:KnownNetworks'.");
                    }

                    opts.KnownIPNetworks.Add(network);
                }

                if (!env.IsDevelopment() && opts.KnownProxies.Count == 0 && opts.KnownIPNetworks.Count == 0)
                {
                    throw new InvalidOperationException(
                        "'ReverseProxy:UseForwardedHeaders' is true in non-development, but no 'KnownProxies' or 'KnownNetworks' are configured.");
                }
            });

        return services;
    }

    public static void ValidateApiSecurityOptions(this IServiceProvider services)
    {
        _ = services.GetRequiredService<IOptions<Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions>>().Value;
        _ = services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
    }
}
