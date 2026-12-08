using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Infrastructure.Security;

namespace OpenFlowErp.Tests.Architecture;

public sealed class EndpointAuthorizationTests
{
    [Fact]
    public void EveryInventoryEndpoint_RequiresPermissionAuthorization()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"openerp_arch_ep_{Guid.NewGuid():N}.db");
        try
        {
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Database:Provider"] = "Sqlite",
                        ["Database:ConnectionString"] = $"Data Source={dbPath};Pooling=False",
                        ["Database:AutoMigrateOnStartup"] = "false",
                        ["Identity:Jwt:SigningKey"] = "arch-test-signing-key-at-least-32-bytes-long!"
                    });
                });
            });

            var dataSource = factory.Services.GetRequiredService<EndpointDataSource>();
            var inventoryEndpoints = dataSource.Endpoints
                .OfType<RouteEndpoint>()
                .Where(e => e.RoutePattern.RawText?.StartsWith("/api/inventory", StringComparison.OrdinalIgnoreCase) == true)
                .ToList();

            Assert.NotEmpty(inventoryEndpoints);

            foreach (var endpoint in inventoryEndpoints)
            {
                var allowAnonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>();
                Assert.Null(allowAnonymous);

                var authorizeData = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();
                Assert.True(
                    authorizeData.Any(a => a.Policy?.StartsWith(PermissionPolicyConstants.PolicyPrefix, StringComparison.Ordinal) == true),
                    $"Endpoint '{endpoint.DisplayName}' ({endpoint.RoutePattern.RawText}) must declare a '{PermissionPolicyConstants.PolicyPrefix}*' policy.");
            }
        }
        finally
        {
            if (File.Exists(dbPath))
            {
                try
                {
                    File.Delete(dbPath);
                }
                catch (IOException)
                {
                }
            }
        }
    }

    [Fact]
    public void EveryOrganizationEndpoint_RequiresPermissionAuthorization()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"openerp_arch_org_{Guid.NewGuid():N}.db");
        try
        {
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Database:Provider"] = "Sqlite",
                        ["Database:ConnectionString"] = $"Data Source={dbPath};Pooling=False",
                        ["Database:AutoMigrateOnStartup"] = "false",
                        ["Identity:Jwt:SigningKey"] = "arch-test-signing-key-at-least-32-bytes-long!"
                    });
                });
            });

            var dataSource = factory.Services.GetRequiredService<EndpointDataSource>();
            var orgEndpoints = dataSource.Endpoints
                .OfType<RouteEndpoint>()
                .Where(e => e.RoutePattern.RawText?.StartsWith("/api/organization", StringComparison.OrdinalIgnoreCase) == true)
                .ToList();

            Assert.NotEmpty(orgEndpoints);

            foreach (var endpoint in orgEndpoints)
            {
                var allowAnonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>();
                Assert.Null(allowAnonymous);

                var authorizeData = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();
                Assert.True(
                    authorizeData.Any(a => a.Policy?.StartsWith(PermissionPolicyConstants.PolicyPrefix, StringComparison.Ordinal) == true),
                    $"Endpoint '{endpoint.DisplayName}' ({endpoint.RoutePattern.RawText}) must declare a '{PermissionPolicyConstants.PolicyPrefix}*' policy.");
            }
        }
        finally
        {
            if (File.Exists(dbPath))
            {
                try
                {
                    File.Delete(dbPath);
                }
                catch (IOException)
                {
                }
            }
        }
    }

    [Fact]
    public void EveryCatalogEndpoint_RequiresPermissionAuthorization()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"openerp_arch_cat_{Guid.NewGuid():N}.db");
        try
        {
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Database:Provider"] = "Sqlite",
                        ["Database:ConnectionString"] = $"Data Source={dbPath};Pooling=False",
                        ["Database:AutoMigrateOnStartup"] = "false",
                        ["Identity:Jwt:SigningKey"] = "arch-test-signing-key-at-least-32-bytes-long!"
                    });
                });
            });

            var dataSource = factory.Services.GetRequiredService<EndpointDataSource>();
            var catalogEndpoints = dataSource.Endpoints
                .OfType<RouteEndpoint>()
                .Where(e => e.RoutePattern.RawText?.StartsWith("/api/catalog", StringComparison.OrdinalIgnoreCase) == true)
                .ToList();

            Assert.NotEmpty(catalogEndpoints);

            foreach (var endpoint in catalogEndpoints)
            {
                var allowAnonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>();
                Assert.Null(allowAnonymous);

                var authorizeData = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();
                Assert.True(
                    authorizeData.Any(a => a.Policy?.StartsWith(PermissionPolicyConstants.PolicyPrefix, StringComparison.Ordinal) == true),
                    $"Endpoint '{endpoint.DisplayName}' ({endpoint.RoutePattern.RawText}) must declare a '{PermissionPolicyConstants.PolicyPrefix}*' policy.");
            }
        }
        finally
        {
            if (File.Exists(dbPath))
            {
                try
                {
                    File.Delete(dbPath);
                }
                catch (IOException)
                {
                }
            }
        }
    }
}
