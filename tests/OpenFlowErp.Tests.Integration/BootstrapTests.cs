using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using OpenFlowErp.Api.Bootstrap;
using OpenFlowErp.Infrastructure.Modules;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Infrastructure.Security;
using OpenFlowErp.Modules.Accounting;
using OpenFlowErp.Modules.Accounting.Application;
using OpenFlowErp.Modules.Identity;
using OpenFlowErp.Modules.Identity.Persistence;
using OpenFlowErp.Modules.Organization;
using OpenFlowErp.Modules.Organization.Application;
using OpenFlowErp.Tests.Integration.Postgres;

namespace OpenFlowErp.Tests.Integration;

public sealed class BootstrapTests : IClassFixture<PostgresDatabaseFixture>, IAsyncLifetime
{
    private readonly PostgresDatabaseFixture _database;
    private ServiceProvider? _services;

    public BootstrapTests(PostgresDatabaseFixture database) => _database = database;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrEmpty(_database.ConnectionString))
        {
            return;
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "PostgreSQL",
                ["Database:ConnectionString"] = _database.ConnectionString,
                ["Bootstrap:Enabled"] = "true",
                ["Bootstrap:BaseCurrencyCode"] = "EUR",
                ["Bootstrap:FiscalYearStartMonth"] = "1",
                ["Bootstrap:DefaultTimezoneId"] = "UTC",
                ["Bootstrap:DateFormat"] = "yyyy-MM-dd",
                ["Bootstrap:CompanyLegalName"] = "OpenFlow Test Corp",
                ["Bootstrap:InitialFiscalYear"] = "2026",
                ["Identity:BootstrapAdmin:Enabled"] = "true",
                ["Identity:BootstrapAdmin:Email"] = "admin@openflow.test",
                ["Identity:BootstrapAdmin:DisplayName"] = "Test System Admin",
                ["Identity:BootstrapAdmin:Password"] = "TestAdmin#2026!"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new TestHostEnvironment());
        services.AddPermissionAuthorization();
        services.AddDatabaseInfrastructure(configuration);
        services.AddModule<IdentityModule>(configuration);
        services.AddModule<OrganizationModule>(configuration);
        services.AddModule<AccountingModule>(configuration);
        services.Configure<BootstrapOptions>(configuration.GetSection(BootstrapOptions.SectionName));
        services.AddScoped<SystemBootstrapService>();

        _services = services.BuildServiceProvider();

        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ModuleDatabaseMigrator>().MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task RunAsync_SeedsDefaultsOnFirstRun_AndIsIdempotentOnRepeatWithoutOverwriting()
    {
        // 1. First run: seeds all baseline configuration
        await using (var scope = _services!.CreateAsyncScope())
        {
            var bootstrap = scope.ServiceProvider.GetRequiredService<SystemBootstrapService>();
            await bootstrap.RunAsync();
        }

        await using (var verifyScope = _services!.CreateAsyncScope())
        {
            var companyService = verifyScope.ServiceProvider.GetRequiredService<OrganizationCompanyService>();
            var fiscalService = verifyScope.ServiceProvider.GetRequiredService<FiscalCalendarService>();
            var sequenceService = verifyScope.ServiceProvider.GetRequiredService<NumberSequenceService>();
            var accountService = verifyScope.ServiceProvider.GetRequiredService<AccountService>();
            var identityDb = verifyScope.ServiceProvider.GetRequiredService<IdentityDbContext>();

            var settings = await companyService.GetSettingsAsync();
            Assert.NotNull(settings);
            Assert.Equal("EUR", settings.BaseCurrencyCode);
            Assert.Equal(1, settings.FiscalYearStartMonth);
            Assert.Equal("UTC", settings.DefaultTimezoneId);
            Assert.Equal("yyyy-MM-dd", settings.DateFormat);
            Assert.True(settings.IsInitialized);

            var profile = await companyService.GetProfileAsync();
            Assert.NotNull(profile);
            Assert.Equal("OpenFlow Test Corp", profile.LegalName);

            var fiscalYears = await fiscalService.GetFiscalYearsAsync();
            var fy = Assert.Single(fiscalYears);
            Assert.Equal("FY2026", fy.Name);
            Assert.Equal(new DateOnly(2026, 1, 1), fy.StartDate);
            Assert.Equal(13, fy.Periods.Count); // 12 monthly + 1 adjustment period

            var accounts = await accountService.GetAccountsAsync(null, null, null, 1, 100, CancellationToken.None);
            Assert.Equal(14, accounts.TotalCount);

            var ar = accounts.Items.Single(a => a.Code == "1200");
            Assert.True(ar.IsControlAccount);
            Assert.Equal("AccountsReceivable", ar.ControlAccountType);

            var ap = accounts.Items.Single(a => a.Code == "2100");
            Assert.True(ap.IsControlAccount);
            Assert.Equal("AccountsPayable", ap.ControlAccountType);

            var sequences = await sequenceService.GetSequencesAsync();
            Assert.Equal(9, sequences.Count);
            Assert.Contains(sequences, s => s.DocumentType == "JE" && s.Prefix == "JE-");
            Assert.Contains(sequences, s => s.DocumentType == "PO" && s.Prefix == "PO-");
            Assert.Contains(sequences, s => s.DocumentType == "SINV" && s.Prefix == "SINV-");
            Assert.Contains(sequences, s => s.DocumentType == "PBILL" && s.Prefix == "PBILL-");

            var users = await identityDb.Users.AsNoTracking().ToListAsync();
            var admin = Assert.Single(users);
            Assert.Equal("admin@openflow.test", admin.Email);
        }

        // 2. Simulate user customizing settings, profile, and a number sequence
        await using (var modifyScope = _services!.CreateAsyncScope())
        {
            var companyService = modifyScope.ServiceProvider.GetRequiredService<OrganizationCompanyService>();
            var sequenceService = modifyScope.ServiceProvider.GetRequiredService<NumberSequenceService>();

            await companyService.UpsertSettingsAsync(
                new UpsertCompanySettingsRequest("GBP", 4, "Europe/London", "dd/MM/yyyy", false, MarkInitialized: true));

            await companyService.UpsertProfileAsync(
                new UpsertCompanyProfileRequest("Modified Corp", null, null, null, null, null, null, null, null, null, null, null));

            await sequenceService.UpdateSequenceAsync(
                "JE",
                new UpdateNumberSequenceRequest("JRN-"));
        }

        // 3. Second run: must create zero duplicates and preserve user modifications
        await using (var repeatScope = _services!.CreateAsyncScope())
        {
            var bootstrap = repeatScope.ServiceProvider.GetRequiredService<SystemBootstrapService>();
            await bootstrap.RunAsync();
        }

        await using (var finalScope = _services!.CreateAsyncScope())
        {
            var companyService = finalScope.ServiceProvider.GetRequiredService<OrganizationCompanyService>();
            var fiscalService = finalScope.ServiceProvider.GetRequiredService<FiscalCalendarService>();
            var sequenceService = finalScope.ServiceProvider.GetRequiredService<NumberSequenceService>();
            var accountService = finalScope.ServiceProvider.GetRequiredService<AccountService>();
            var identityDb = finalScope.ServiceProvider.GetRequiredService<IdentityDbContext>();

            var settings = await companyService.GetSettingsAsync();
            Assert.NotNull(settings);
            Assert.Equal("GBP", settings.BaseCurrencyCode);
            Assert.Equal(4, settings.FiscalYearStartMonth);
            Assert.Equal("Europe/London", settings.DefaultTimezoneId);
            Assert.Equal("dd/MM/yyyy", settings.DateFormat);

            var profile = await companyService.GetProfileAsync();
            Assert.NotNull(profile);
            Assert.Equal("Modified Corp", profile.LegalName);

            Assert.Single(await fiscalService.GetFiscalYearsAsync());

            var accounts = await accountService.GetAccountsAsync(null, null, null, 1, 100, CancellationToken.None);
            Assert.Equal(14, accounts.TotalCount);

            var sequences = await sequenceService.GetSequencesAsync();
            Assert.Equal(9, sequences.Count);
            Assert.Contains(sequences, s => s.DocumentType == "JE" && s.Prefix == "JRN-");

            Assert.Single(await identityDb.Users.AsNoTracking().ToListAsync());
        }
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "OpenFlowErp.Tests.Integration";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
