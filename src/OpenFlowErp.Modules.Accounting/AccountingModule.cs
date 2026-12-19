using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenFlowErp.Core.AI;
using OpenFlowErp.Core.Security;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Accounting.AI;
using OpenFlowErp.Modules.Accounting.Application;
using OpenFlowErp.Modules.Accounting.Contracts;
using OpenFlowErp.Modules.Accounting.Endpoints;
using OpenFlowErp.Modules.Accounting.Persistence;

namespace OpenFlowErp.Modules.Accounting;

public sealed class AccountingModule : IWebModule, IPermissionProvider
{
    public string Name => AccountingPermissions.ModuleName;

    public string DisplayName => "Accounting";

    public Version Version => new(0, 1, 0);

    public string ModuleName => Name;

    public IReadOnlyCollection<PermissionDefinition> GetPermissions() => AccountingPermissions.All;

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddPostgresModuleDbContext<AccountingDbContext, PostgresAccountingDbContext>(
            configuration,
            AccountingDbContext.SchemaName);

        services.AddScoped<AccountService>();
        services.AddScoped<IAccountingQueryService>(sp => sp.GetRequiredService<AccountService>());
        services.AddScoped<JournalService>();
        services.AddScoped<IAccountingPostingService>(sp => sp.GetRequiredService<JournalService>());
        services.AddScoped<FinancialReportingService>();

        services.AddScoped<AccountingAiIntegration>();
        services.AddScoped<IAiModuleMetadataProvider>(sp => sp.GetRequiredService<AccountingAiIntegration>());
        services.AddScoped<IModuleQueryHandler>(sp => sp.GetRequiredService<AccountingAiIntegration>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapAccountingEndpoints();
        endpoints.MapFinancialReportingEndpoints();
    }
}
