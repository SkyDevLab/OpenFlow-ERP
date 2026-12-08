using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using OpenFlowErp.Core.Modules;
using OpenFlowErp.Core.Security;

namespace OpenFlowErp.Infrastructure.Modules;

/// <summary>
/// Extension methods for explicit module registration, middleware, endpoint mapping, and initialization.
/// </summary>
public static class ModuleExtensions
{
    /// <summary>
    /// Registers a module after validating its descriptor and rejecting duplicate module types or names.
    /// </summary>
    /// <exception cref="ArgumentException">The module descriptor is invalid.</exception>
    /// <exception cref="InvalidOperationException">The module type or name is already registered.</exception>
    public static IServiceCollection AddModule<TModule>(
        this IServiceCollection services,
        IConfiguration configuration)
        where TModule : class, IModule, new()
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var module = new TModule();
        var descriptor = ModuleDescriptor.FromModule(module);

        GetOrCreateRegistry(services).Register(typeof(TModule), descriptor);

        services.AddSingleton<IModule>(module);
        services.AddSingleton(descriptor);

        if (module is IPermissionProvider permissionProvider)
        {
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IPermissionProvider>(permissionProvider));
        }

        module.ConfigureServices(services, configuration);

        return services;
    }

    /// <summary>
    /// Adds middleware contributed by <see cref="IWebModule"/> implementations in registration order.
    /// </summary>
    public static IApplicationBuilder UseModuleMiddleware(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        foreach (var module in app.ApplicationServices.GetServices<IModule>().OfType<IWebModule>())
        {
            module.ConfigureMiddleware(app);
        }

        return app;
    }

    /// <summary>
    /// Maps HTTP endpoints contributed by <see cref="IWebModule"/> implementations.
    /// </summary>
    public static IEndpointRouteBuilder MapModuleEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        foreach (var module in endpoints.ServiceProvider.GetServices<IModule>().OfType<IWebModule>())
        {
            module.MapEndpoints(endpoints);
        }

        return endpoints;
    }

    /// <summary>
    /// Runs <see cref="IModule.InitializeAsync"/> for every registered module within a single DI scope.
    /// </summary>
    public static async Task InitializeModulesAsync(
        this IHost host,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(host);

        using var scope = host.Services.CreateScope();
        var modules = scope.ServiceProvider.GetServices<IModule>();

        foreach (var module in modules)
        {
            await module.InitializeAsync(scope.ServiceProvider, cancellationToken);
        }
    }

    private static ModuleRegistry GetOrCreateRegistry(IServiceCollection services)
    {
        var registry = services
            .Where(d => d.ServiceType == typeof(ModuleRegistry))
            .Select(d => d.ImplementationInstance)
            .OfType<ModuleRegistry>()
            .FirstOrDefault();

        if (registry is null)
        {
            registry = new ModuleRegistry();
            services.AddSingleton(registry);
        }

        return registry;
    }

    private sealed class ModuleRegistry
    {
        private readonly Dictionary<Type, ModuleDescriptor> _byType = [];
        private readonly Dictionary<string, Type> _byName = new(StringComparer.OrdinalIgnoreCase);

        public void Register(Type moduleType, ModuleDescriptor descriptor)
        {
            if (_byType.ContainsKey(moduleType))
            {
                throw new InvalidOperationException(
                    $"Module type '{moduleType.FullName}' is already registered.");
            }

            if (_byName.TryGetValue(descriptor.Name, out var existingType))
            {
                throw new InvalidOperationException(
                    $"Module name '{descriptor.Name}' is already registered by '{existingType.FullName}'.");
            }

            _byType.Add(moduleType, descriptor);
            _byName.Add(descriptor.Name, moduleType);
        }
    }
}
