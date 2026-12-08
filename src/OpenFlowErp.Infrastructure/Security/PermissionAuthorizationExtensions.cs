using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenFlowErp.Core.Security;

namespace OpenFlowErp.Infrastructure.Security;

public static class PermissionAuthorizationExtensions
{
    /// <summary>
    /// Registers dynamic permission authorization policy support and the validated <see cref="PermissionCatalog"/>.
    /// </summary>
    public static IServiceCollection AddPermissionAuthorization(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddAuthorization();
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionAuthorizationPolicyProvider>();
        services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.TryAddSingleton<PermissionCatalog>();

        return services;
    }

    /// <summary>
    /// Registers an <see cref="IPermissionProvider"/> for a module without duplicating the same provider type.
    /// </summary>
    public static IServiceCollection AddPermissionProvider<TProvider>(this IServiceCollection services)
        where TProvider : class, IPermissionProvider
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IPermissionProvider, TProvider>());
        return services;
    }

    /// <summary>
    /// Requires the specified permission code on an endpoint.
    /// </summary>
    public static RouteHandlerBuilder RequirePermission(this RouteHandlerBuilder builder, string permission)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.RequireAuthorization(PermissionPolicyConstants.GetPolicyName(permission));
    }

    /// <summary>
    /// Requires the specified permission code on all endpoints in a route group.
    /// </summary>
    public static RouteGroupBuilder RequirePermission(this RouteGroupBuilder builder, string permission)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.RequireAuthorization(PermissionPolicyConstants.GetPolicyName(permission));
    }
}
