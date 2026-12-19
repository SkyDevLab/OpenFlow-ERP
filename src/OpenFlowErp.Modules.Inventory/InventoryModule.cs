using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Core.AI;
using OpenFlowErp.Core.Security;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Catalog.Contracts;
using OpenFlowErp.Modules.Inventory.AI;
using OpenFlowErp.Modules.Inventory.Application;
using OpenFlowErp.Modules.Inventory.Contracts;
using OpenFlowErp.Modules.Inventory.Endpoints;
using OpenFlowErp.Modules.Inventory.Persistence;

namespace OpenFlowErp.Modules.Inventory;

/// <summary>
/// Inventory module registration, permission declaration, and endpoint configuration.
/// </summary>
public sealed class InventoryModule : IWebModule, IPermissionProvider
{
    public string Name => InventoryPermissions.ModuleName;

    public string DisplayName => "Inventory Management";

    public Version Version => new(0, 2, 0);

    public string ModuleName => Name;

    public IReadOnlyCollection<PermissionDefinition> GetPermissions() => InventoryPermissions.All;

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<InventoryDbContext, SqliteInventoryDbContext, PostgresInventoryDbContext>(
            configuration,
            InventoryDbContext.SchemaName);

        services.AddScoped<InventoryCatalogService>();
        services.AddScoped<InventoryStockService>();
        services.AddScoped<IInventoryStockOperationService, InventoryStockOperationService>();
        services.AddScoped<InventoryDashboardQueryService>();
        services.AddScoped<InventoryValuationQueryService>();
        services.AddScoped<InventoryMovementQueryService>();
        services.AddScoped<IUnitPrecisionChangeGuard, InventoryPrecisionGuard>();

        services.AddScoped<InventoryAiIntegration>();
        services.AddScoped<IAiModuleMetadataProvider>(sp => sp.GetRequiredService<InventoryAiIntegration>());
        services.AddScoped<IModuleQueryHandler>(sp => sp.GetRequiredService<InventoryAiIntegration>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapInventoryEndpoints();
    }
}
