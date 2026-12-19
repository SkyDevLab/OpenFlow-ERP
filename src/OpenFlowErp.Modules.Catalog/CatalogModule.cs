using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Core.AI;
using OpenFlowErp.Core.Security;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Catalog.AI;
using OpenFlowErp.Modules.Catalog.Application;
using OpenFlowErp.Modules.Catalog.Contracts;
using OpenFlowErp.Modules.Catalog.Endpoints;
using OpenFlowErp.Modules.Catalog.Persistence;

namespace OpenFlowErp.Modules.Catalog;

public sealed class CatalogModule : IWebModule, IPermissionProvider
{
    public string Name => CatalogPermissions.ModuleName;

    public string DisplayName => "Product Catalog";

    public Version Version => new(0, 1, 0);

    public string ModuleName => Name;

    public IReadOnlyCollection<PermissionDefinition> GetPermissions() => CatalogPermissions.All;

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<CatalogDbContext, SqliteCatalogDbContext, PostgresCatalogDbContext>(
            configuration,
            CatalogDbContext.SchemaName);

        services.AddScoped<CatalogService>();
        services.AddScoped<ICatalogQueryService, CatalogQueryService>();

        services.AddScoped<CatalogAiIntegration>();
        services.AddScoped<IAiModuleMetadataProvider>(sp => sp.GetRequiredService<CatalogAiIntegration>());
        services.AddScoped<IModuleQueryHandler>(sp => sp.GetRequiredService<CatalogAiIntegration>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapCatalogEndpoints();
    }
}
