using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Core.AI;
using OpenFlowErp.Core.Security;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Organization.AI;
using OpenFlowErp.Modules.Organization.Application;
using OpenFlowErp.Modules.Organization.Contracts;
using OpenFlowErp.Modules.Organization.Endpoints;
using OpenFlowErp.Modules.Organization.Persistence;

namespace OpenFlowErp.Modules.Organization;

public sealed class OrganizationModule : IWebModule, IPermissionProvider
{
    public string Name => OrganizationPermissions.ModuleName;

    public string DisplayName => "Organization & Fiscal Calendar";

    public Version Version => new(0, 1, 0);

    public string ModuleName => Name;

    public IReadOnlyCollection<PermissionDefinition> GetPermissions() => OrganizationPermissions.All;

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddPostgresModuleDbContext<OrganizationDbContext, PostgresOrganizationDbContext>(
            configuration,
            OrganizationDbContext.SchemaName);

        services.AddScoped<OrganizationCompanyService>();
        services.AddScoped<FiscalCalendarService>();
        services.AddScoped<NumberSequenceService>();
        services.AddScoped<INumberSequenceService>(sp => sp.GetRequiredService<NumberSequenceService>());
        services.AddScoped<IOrganizationQueryService, OrganizationQueryService>();

        services.AddScoped<OrganizationAiIntegration>();
        services.AddScoped<IAiModuleMetadataProvider>(sp => sp.GetRequiredService<OrganizationAiIntegration>());
        services.AddScoped<IModuleQueryHandler>(sp => sp.GetRequiredService<OrganizationAiIntegration>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapOrganizationEndpoints();
    }
}
