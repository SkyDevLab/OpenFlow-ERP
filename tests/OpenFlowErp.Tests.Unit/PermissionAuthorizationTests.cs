using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenFlowErp.Core.Modules;
using OpenFlowErp.Core.Security;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Security;

namespace OpenFlowErp.Tests.Unit;

public sealed class PermissionAuthorizationTests
{
    [Fact]
    public void PermissionDefinition_ValidInputs_ConstructsNormalizedRecord()
    {
        var def = new PermissionDefinition(
            "inventory.products.read",
            "inventory",
            "  Read Products ",
            "  View product catalog  ");

        Assert.Equal("inventory.products.read", def.Code);
        Assert.Equal("inventory", def.ModuleName);
        Assert.Equal("Read Products", def.DisplayName);
        Assert.Equal("View product catalog", def.Description);
    }

    [Theory]
    [InlineData("", "inventory")]
    [InlineData("Inventory.Products.Read", "inventory")]
    [InlineData("inventory", "inventory")]
    [InlineData("inventory.products.", "inventory")]
    [InlineData("sales.orders.read", "inventory")]
    public void PermissionDefinition_InvalidCodeOrOwnershipMismatch_ThrowsArgumentException(
        string code,
        string moduleName)
    {
        Assert.Throws<ArgumentException>(() =>
            new PermissionDefinition(code, moduleName, "Display", "Description"));
    }

    [Theory]
    [InlineData("", "Description")]
    [InlineData("Display", "")]
    public void PermissionDefinition_BlankMetadata_ThrowsArgumentException(string displayName, string description)
    {
        Assert.Throws<ArgumentException>(() =>
            new PermissionDefinition("inventory.products.read", "inventory", displayName, description));
    }

    [Fact]
    public void PermissionCatalogValidator_DuplicateCodeWithinOrAcrossProviders_Throws()
    {
        var providerA = new StubPermissionProvider("inventory",
            new PermissionDefinition("inventory.products.read", "inventory", "Read", "Read products"),
            new PermissionDefinition("inventory.products.read", "inventory", "Read Dup", "Duplicate"));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            PermissionCatalogValidator.Validate([providerA]));
        Assert.Contains("Duplicate permission code", ex.Message);

        var providerB1 = new StubPermissionProvider("inventory",
            new PermissionDefinition("inventory.products.read", "inventory", "Read", "Read products"));
        var providerB2 = new StubPermissionProvider("inventory",
            new PermissionDefinition("inventory.products.read", "inventory", "Read 2", "Read products 2"));

        Assert.Throws<InvalidOperationException>(() =>
            PermissionCatalogValidator.Validate([providerB1, providerB2]));
    }

    [Fact]
    public void PermissionCatalogValidator_ProviderModuleMismatch_Throws()
    {
        var provider = new StubPermissionProvider("sales",
            new PermissionDefinition("inventory.products.read", "inventory", "Read", "Read products"));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            PermissionCatalogValidator.Validate([provider]));
        Assert.Contains("does not match provider", ex.Message);
    }

    [Fact]
    public void AddModuleAndAddPermissionProvider_DiscoverPermissionsIntoCatalog()
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder().Build();

        services.AddModule<PermissionBearingModule>(config);
        services.AddPermissionProvider<SecondaryPermissionProvider>();
        services.AddPermissionAuthorization();

        using var provider = services.BuildServiceProvider();
        var catalog = provider.GetRequiredService<PermissionCatalog>();

        Assert.Equal(2, catalog.Permissions.Count);
        Assert.Contains(catalog.Permissions, p => p.Code == "alpha.items.read");
        Assert.Contains(catalog.Permissions, p => p.Code == "beta.orders.create");
    }

    [Fact]
    public async Task PolicyProvider_CreatesDynamicPolicyForValidPermission_AndReturnsNullForUnknownOrMalformed()
    {
        var provider = new PermissionAuthorizationPolicyProvider(Options.Create(new AuthorizationOptions()));

        var validPolicy = await provider.GetPolicyAsync("Permission:inventory.products.read");
        Assert.NotNull(validPolicy);
        var requirement = Assert.Single(validPolicy!.Requirements.OfType<PermissionAuthorizationRequirement>());
        Assert.Equal("inventory.products.read", requirement.Permission);

        // Unknown / malformed policies must return null (fail closed)
        Assert.Null(await provider.GetPolicyAsync("Permission:"));
        Assert.Null(await provider.GetPolicyAsync("Permission:INVALID_CODE"));
        Assert.Null(await provider.GetPolicyAsync("UnknownCustomPolicy"));
    }

    [Fact]
    public async Task AuthorizationHandler_FailsClosed_WhenUnauthenticatedOrNoCheckerRegistered()
    {
        var services = new ServiceCollection();
        services.AddPermissionAuthorization();
        using var sp = services.BuildServiceProvider();

        var handler = new PermissionAuthorizationHandler(sp.GetRequiredService<IServiceScopeFactory>());
        var requirement = new PermissionAuthorizationRequirement("inventory.products.read");

        // Unauthenticated principal -> does not succeed
        var unauthContext = new AuthorizationHandlerContext(
            [requirement],
            new ClaimsPrincipal(new ClaimsIdentity()),
            resource: null);
        await handler.HandleAsync(unauthContext);
        Assert.False(unauthContext.HasSucceeded);

        // Authenticated principal but NO IPermissionChecker registered -> explicitly fails closed
        var authPrincipal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1")], "Bearer"));
        var noCheckerContext = new AuthorizationHandlerContext([requirement], authPrincipal, resource: null);
        await handler.HandleAsync(noCheckerContext);
        Assert.False(noCheckerContext.HasSucceeded);
        Assert.True(noCheckerContext.HasFailed);
    }

    [Fact]
    public async Task AuthorizationHandler_EvaluatesPermissionCheckerAsynchronously()
    {
        var services = new ServiceCollection();
        services.AddScoped<IPermissionChecker>(_ => new StubPermissionChecker(["inventory.products.read"]));
        services.AddPermissionAuthorization();
        using var sp = services.BuildServiceProvider();

        var handler = new PermissionAuthorizationHandler(sp.GetRequiredService<IServiceScopeFactory>());
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1")], "Bearer"));

        var grantedReq = new PermissionAuthorizationRequirement("inventory.products.read");
        var grantedCtx = new AuthorizationHandlerContext([grantedReq], principal, resource: null);
        await handler.HandleAsync(grantedCtx);
        Assert.True(grantedCtx.HasSucceeded);

        var deniedReq = new PermissionAuthorizationRequirement("inventory.stock.issue");
        var deniedCtx = new AuthorizationHandlerContext([deniedReq], principal, resource: null);
        await handler.HandleAsync(deniedCtx);
        Assert.False(deniedCtx.HasSucceeded);
        Assert.True(deniedCtx.HasFailed);
    }

    private sealed class StubPermissionProvider : IPermissionProvider
    {
        private readonly PermissionDefinition[] _permissions;

        public StubPermissionProvider(string moduleName, params PermissionDefinition[] permissions)
        {
            ModuleName = moduleName;
            _permissions = permissions;
        }

        public string ModuleName { get; }

        public IReadOnlyCollection<PermissionDefinition> GetPermissions() => _permissions;
    }

    private sealed class PermissionBearingModule : IModule, IPermissionProvider
    {
        public string Name => "alpha";
        public string DisplayName => "Alpha";
        public Version Version => new(1, 0, 0);
        public string ModuleName => Name;

        public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        {
        }

        public IReadOnlyCollection<PermissionDefinition> GetPermissions() =>
        [
            new PermissionDefinition("alpha.items.read", "alpha", "Read Items", "Read alpha items")
        ];
    }

    private sealed class SecondaryPermissionProvider : IPermissionProvider
    {
        public string ModuleName => "beta";

        public IReadOnlyCollection<PermissionDefinition> GetPermissions() =>
        [
            new PermissionDefinition("beta.orders.create", "beta", "Create Orders", "Create beta orders")
        ];
    }

    private sealed class StubPermissionChecker : IPermissionChecker
    {
        private readonly HashSet<string> _granted;

        public StubPermissionChecker(IEnumerable<string> granted)
        {
            _granted = new HashSet<string>(granted, StringComparer.Ordinal);
        }

        public Task<bool> HasPermissionAsync(
            ClaimsPrincipal user,
            string permissionCode,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(_granted.Contains(permissionCode));
    }
}
