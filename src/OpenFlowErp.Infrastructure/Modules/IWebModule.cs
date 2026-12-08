using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using OpenFlowErp.Core.Modules;

namespace OpenFlowErp.Infrastructure.Modules;

/// <summary>
/// Optional web-hosting extension of <see cref="IModule"/> for modules that contribute middleware or HTTP endpoints.
/// Kept outside the shared kernel so Core stays free of ASP.NET Core dependencies.
/// </summary>
public interface IWebModule : IModule
{
    /// <summary>
    /// Adds module middleware to the request pipeline. Invoked by
    /// <see cref="ModuleExtensions.UseModuleMiddleware"/> in module registration order,
    /// after host-level exception handling and before endpoints are executed.
    /// </summary>
    void ConfigureMiddleware(IApplicationBuilder app)
    {
    }

    /// <summary>
    /// Maps the module's HTTP endpoints. Invoked by <see cref="ModuleExtensions.MapModuleEndpoints"/>.
    /// </summary>
    void MapEndpoints(IEndpointRouteBuilder endpoints);
}
