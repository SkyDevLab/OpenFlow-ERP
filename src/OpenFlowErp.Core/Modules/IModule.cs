using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace OpenFlowErp.Core.Modules;

/// <summary>
/// Defines the host-agnostic contract for a modular monolith business module.
/// </summary>
/// <remarks>
/// The shared kernel deliberately has no ASP.NET Core dependency. Modules that expose HTTP endpoints
/// or middleware additionally implement <c>IWebModule</c> from the Infrastructure layer.
/// </remarks>
public interface IModule
{
    /// <summary>
    /// Gets the unique machine-readable identifier of the module (e.g., "identity").
    /// Must satisfy <see cref="ModuleDescriptor.NamePattern"/>.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the human-readable display name of the module.
    /// </summary>
    string DisplayName { get; }

    /// <summary>
    /// Gets the semantic version of the module.
    /// </summary>
    Version Version { get; }

    /// <summary>
    /// Registers module services, including the module-owned DbContext, into the dependency injection container.
    /// </summary>
    void ConfigureServices(IServiceCollection services, IConfiguration configuration);

    /// <summary>
    /// Performs asynchronous module initialization after the application host is built.
    /// </summary>
    Task InitializeAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
