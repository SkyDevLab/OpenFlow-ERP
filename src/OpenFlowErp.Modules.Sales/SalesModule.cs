using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Core.AI;
using OpenFlowErp.Core.Security;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Sales.AI;
using OpenFlowErp.Modules.Sales.Application;
using OpenFlowErp.Modules.Sales.Endpoints;
using OpenFlowErp.Modules.Sales.Persistence;

namespace OpenFlowErp.Modules.Sales;

public sealed class SalesModule : IWebModule, IPermissionProvider
{
    public string Name => SalesPermissions.ModuleName;

    public string DisplayName => "Sales";

    public Version Version => new(0, 1, 0);

    public string ModuleName => Name;

    public IReadOnlyCollection<PermissionDefinition> GetPermissions() => SalesPermissions.All;

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddPostgresModuleDbContext<SalesDbContext, PostgresSalesDbContext>(
            configuration,
            SalesDbContext.SchemaName);

        services.AddScoped<CustomerService>();
        services.AddScoped<QuotationService>();
        services.AddScoped<SalesOrderService>();
        services.AddScoped<SalesInvoiceService>();
        services.AddScoped<CustomerPaymentService>();

        services.AddScoped<SalesAiIntegration>();
        services.AddScoped<IAiModuleMetadataProvider>(sp => sp.GetRequiredService<SalesAiIntegration>());
        services.AddScoped<IModuleQueryHandler>(sp => sp.GetRequiredService<SalesAiIntegration>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapSalesEndpoints();
    }
}
