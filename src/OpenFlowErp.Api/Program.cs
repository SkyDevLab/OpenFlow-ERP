using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using OpenFlowErp.Api.Bootstrap;
using OpenFlowErp.Api.Health;
using OpenFlowErp.Api.Infrastructure;
using OpenFlowErp.Core.Modules;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Outbox;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Accounting;
using OpenFlowErp.Modules.Assistant;
using OpenFlowErp.Modules.Catalog;
using OpenFlowErp.Modules.Identity;
using OpenFlowErp.Modules.Inventory;
using OpenFlowErp.Modules.Organization;
using OpenFlowErp.Modules.Purchasing;
using OpenFlowErp.Modules.Sales;

var builder = WebApplication.CreateBuilder(args);

// Secrets mounted as files (Docker/Kubernetes secrets), e.g. a file named "Database__ConnectionString".
// Optional: environment variables remain the primary production configuration source.
builder.Configuration.AddKeyPerFile(
    Environment.GetEnvironmentVariable("OPENERP_SECRETS_PATH") ?? "/run/secrets",
    optional: true);

// Logging
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
if (builder.Environment.IsDevelopment())
{
    builder.Logging.AddDebug();
}

// Exception handling & ProblemDetails
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// CORS, ForwardedHeaders, HTTPS/HSTS hardening
builder.Services.AddApiSecurityHardening(builder.Configuration);

// OpenAPI
builder.Services.AddOpenApi();

// Database infrastructure (validates configuration and fails fast when it is missing)
builder.Services.AddDatabaseInfrastructure(builder.Configuration);
builder.Services.AddOutboxInfrastructure(builder.Configuration);

// Authorization & module permission policies
builder.Services.AddPermissionAuthorization();

// Modules (explicit registration, no reflection scanning). Each module registers its own DbContext.
builder.Services.AddModule<IdentityModule>(builder.Configuration);
builder.Services.AddModule<OrganizationModule>(builder.Configuration);
builder.Services.AddModule<CatalogModule>(builder.Configuration);
builder.Services.AddModule<InventoryModule>(builder.Configuration);
builder.Services.AddModule<PurchasingModule>(builder.Configuration);
builder.Services.AddModule<SalesModule>(builder.Configuration);

// First-run idempotent bootstrap configuration
builder.Services.Configure<BootstrapOptions>(
    builder.Configuration.GetSection(BootstrapOptions.SectionName));
builder.Services.AddScoped<SystemBootstrapService>();
builder.Services.AddModule<AccountingModule>(builder.Configuration);
builder.Services.AddModule<AssistantModule>(builder.Configuration);

// Health checks: liveness never touches the database; readiness checks connectivity and pending migrations.
builder.Services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy("Application host is running."), tags: ["live"])
    .AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

var app = builder.Build();

// Validate database & API security options eagerly at startup
app.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value
    .ValidateForEnvironment(app.Environment.IsDevelopment());
app.Services.ValidateApiSecurityOptions();

var runMigrateCli = args.Contains("--migrate", StringComparer.OrdinalIgnoreCase);
var runBootstrapCli = args.Contains("--bootstrap", StringComparer.OrdinalIgnoreCase);

// Apply pending module migrations on startup when configured (development default) or via --migrate CLI.
// Production applies migrations out-of-band with EF migration bundles, idempotent scripts, or --migrate.
if (runMigrateCli || app.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value.AutoMigrateOnStartup)
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<ModuleDatabaseMigrator>().MigrateAsync();
    if (runMigrateCli && !runBootstrapCli)
    {
        return;
    }
}

await app.InitializeModulesAsync();

if (runBootstrapCli || app.Services.GetRequiredService<IOptions<BootstrapOptions>>().Value.Enabled)
{
    using var bootstrapScope = app.Services.CreateScope();
    await bootstrapScope.ServiceProvider.GetRequiredService<SystemBootstrapService>().RunAsync();
    if (runBootstrapCli)
    {
        return;
    }
}

// 1. Exception handling
app.UseExceptionHandler();

// 2. Trusted reverse-proxy forwarded headers (only when explicitly configured)
if (app.Services.GetRequiredService<IOptions<ReverseProxyOptions>>().Value.UseForwardedHeaders)
{
    app.UseForwardedHeaders();
}

// 3. HSTS and HTTPS redirection in non-development environments
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    if (app.Services.GetRequiredService<IOptions<ApiHostingSecurityOptions>>().Value.RequireHttpsRedirection)
    {
        app.UseHttpsRedirection();
    }
}

// 4. Routing & 5. CORS
app.UseRouting();
app.UseCors(ApiSecurityExtensions.CorsPolicyName);

// 6. Rate limiting, Authentication, and Authorization (via IdentityModule.ConfigureMiddleware)
app.UseModuleMiddleware();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Health check endpoints
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = HealthCheckResponseWriter.WriteJsonResponseAsync
});

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = HealthCheckResponseWriter.WriteJsonResponseAsync
});

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("live"),
    ResponseWriter = HealthCheckResponseWriter.WriteJsonResponseAsync
});

// Root & module diagnostics
app.MapGet("/", (IEnumerable<ModuleDescriptor> modules) => Results.Ok(new
{
    application = "OpenFlowErp",
    status = "Running",
    modules = modules.Select(m => new { m.Name, m.DisplayName, version = m.Version.ToString() })
}))
.WithName("GetApplicationInfo")
.WithTags("System");

// 7. Module endpoints
app.MapModuleEndpoints();

app.Run();

public partial class Program
{
}
