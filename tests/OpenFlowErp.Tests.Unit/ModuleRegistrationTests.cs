using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenFlowErp.Core.Modules;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Modules.Identity;

namespace OpenFlowErp.Tests.Unit;

public sealed class ModuleRegistrationTests
{
    private static readonly IConfiguration Configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = "Data Source=:memory:"
        })
        .Build();

    [Fact]
    public void AddModule_RegistersModuleAndDescriptor()
    {
        var services = new ServiceCollection();

        services.AddModule<IdentityModule>(Configuration);

        using var provider = services.BuildServiceProvider();
        var module = Assert.Single(provider.GetServices<IModule>());
        var descriptor = Assert.Single(provider.GetServices<ModuleDescriptor>());

        Assert.IsType<IdentityModule>(module);
        Assert.Equal("identity", descriptor.Name);
        Assert.Equal("Identity & Access", descriptor.DisplayName);
        Assert.Equal(new Version(0, 2, 0), descriptor.Version);
    }

    [Fact]
    public void AddModule_RejectsDuplicateModuleType()
    {
        var services = new ServiceCollection();
        services.AddModule<TrackingTestModule>(Configuration);

        var ex = Assert.Throws<InvalidOperationException>(() => services.AddModule<TrackingTestModule>(Configuration));

        Assert.Contains(nameof(TrackingTestModule), ex.Message);
    }

    [Fact]
    public void AddModule_RejectsDuplicateModuleName()
    {
        var services = new ServiceCollection();
        services.AddModule<TrackingTestModule>(Configuration);

        var ex = Assert.Throws<InvalidOperationException>(() => services.AddModule<SameNameTestModule>(Configuration));

        Assert.Contains("'tracking_test'", ex.Message);
    }

    [Fact]
    public void AddModule_RejectsInvalidDescriptorBeforeConfiguringServices()
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentException>(() => services.AddModule<InvalidNameTestModule>(Configuration));
        Assert.Empty(services);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("Identity")]
    [InlineData("1identity")]
    [InlineData("identity-module")]
    [InlineData("identity module")]
    [InlineData("a_name_that_is_definitely_longer_than_forty_characters")]
    public void ModuleDescriptor_RejectsInvalidNames(string name)
    {
        Assert.Throws<ArgumentException>(() => new ModuleDescriptor(name, "Display", new Version(1, 0)));
    }

    [Fact]
    public void ModuleDescriptor_RejectsMissingDisplayNameOrVersion()
    {
        Assert.Throws<ArgumentException>(() => new ModuleDescriptor("valid", " ", new Version(1, 0)));
        Assert.Throws<ArgumentNullException>(() => new ModuleDescriptor("valid", "Valid", null!));
    }

    [Fact]
    public async Task InitializeModulesAsync_InvokesModuleInitialization()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddModule<TrackingTestModule>(Configuration);
        using var host = builder.Build();

        await host.InitializeModulesAsync();

        var module = Assert.IsType<TrackingTestModule>(host.Services.GetRequiredService<IModule>());
        Assert.True(module.WasInitialized);
    }

    [Fact]
    public async Task UseModuleMiddleware_AddsWebModuleMiddlewareInRegistrationOrder()
    {
        var services = new ServiceCollection();
        services.AddModule<TrackingTestModule>(Configuration);
        services.AddModule<HeaderTestModule>(Configuration);
        using var provider = services.BuildServiceProvider();

        var app = new ApplicationBuilder(provider);
        app.UseModuleMiddleware();
        app.Run(context =>
        {
            context.Response.Headers["x-terminal"] = "reached";
            return Task.CompletedTask;
        });

        var context = new DefaultHttpContext();
        await app.Build()(context);

        Assert.Equal("header_test", context.Response.Headers["x-module"].ToString());
        Assert.Equal("reached", context.Response.Headers["x-terminal"].ToString());
    }

    private sealed class TrackingTestModule : IModule
    {
        public string Name => "tracking_test";
        public string DisplayName => "Tracking Test";
        public Version Version => new(1, 0, 0);
        public bool WasInitialized { get; private set; }

        public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        {
        }

        public Task InitializeAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken = default)
        {
            WasInitialized = true;
            return Task.CompletedTask;
        }
    }

    private sealed class SameNameTestModule : IModule
    {
        public string Name => "tracking_test";
        public string DisplayName => "Duplicate";
        public Version Version => new(1, 0, 0);

        public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        {
        }
    }

    private sealed class InvalidNameTestModule : IModule
    {
        public string Name => "Invalid Name";
        public string DisplayName => "Invalid";
        public Version Version => new(1, 0, 0);

        public void ConfigureServices(IServiceCollection services, IConfiguration configuration) =>
            throw new InvalidOperationException("Must not be called for an invalid module.");
    }

    private sealed class HeaderTestModule : IWebModule
    {
        public string Name => "header_test";
        public string DisplayName => "Header Test";
        public Version Version => new(1, 0, 0);

        public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        {
        }

        public void ConfigureMiddleware(IApplicationBuilder app) =>
            app.Use(async (context, next) =>
            {
                context.Response.Headers["x-module"] = Name;
                await next(context);
            });

        public void MapEndpoints(IEndpointRouteBuilder endpoints)
        {
        }
    }
}
