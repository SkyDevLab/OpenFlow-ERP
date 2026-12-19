using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Core.AI;
using OpenFlowErp.Core.Security;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Purchasing.AI;
using OpenFlowErp.Modules.Purchasing.Application;
using OpenFlowErp.Modules.Purchasing.Endpoints;
using OpenFlowErp.Modules.Purchasing.Persistence;

namespace OpenFlowErp.Modules.Purchasing;

public sealed class PurchasingModule : IWebModule, IPermissionProvider
{
    public string Name => PurchasingPermissions.ModuleName;

    public string DisplayName => "Purchasing & Procurement";

    public Version Version => new(0, 1, 0);

    public string ModuleName => Name;

    public IReadOnlyCollection<PermissionDefinition> GetPermissions() => PurchasingPermissions.All;

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddPostgresModuleDbContext<PurchasingDbContext, PostgresPurchasingDbContext>(
            configuration,
            PurchasingDbContext.SchemaName);

        services.AddScoped<SupplierService>();
        services.AddScoped<PurchaseOrderService>();
        services.AddScoped<GoodsReceiptService>();
        services.AddScoped<PurchaseBillService>();
        services.AddScoped<SupplierPaymentService>();

        services.AddScoped<PurchasingAiIntegration>();
        services.AddScoped<IAiModuleMetadataProvider>(sp => sp.GetRequiredService<PurchasingAiIntegration>());
        services.AddScoped<IModuleQueryHandler>(sp => sp.GetRequiredService<PurchasingAiIntegration>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPurchasingEndpoints();
    }
}
