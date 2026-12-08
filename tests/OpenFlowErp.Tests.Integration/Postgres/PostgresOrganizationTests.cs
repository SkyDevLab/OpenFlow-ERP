using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Organization.Application;
using OpenFlowErp.Modules.Organization.Domain;
using OpenFlowErp.Modules.Organization.Persistence;

namespace OpenFlowErp.Tests.Integration.Postgres;

public sealed class PostgresOrganizationTests : IClassFixture<PostgresDatabaseFixture>
{
    private readonly PostgresDatabaseFixture _fixture;

    public PostgresOrganizationTests(PostgresDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    [PostgresFact]
    public async Task CompanySettings_And_FiscalCalendar_PersistAndEnforceOverlapRules()
    {
        await using (var migrationContext = CreateContext())
        {
            await migrationContext.Database.MigrateAsync();
        }

        await using var context = CreateContext();
        var companyService = new OrganizationCompanyService(context);
        var savedSettings = await companyService.UpsertSettingsAsync(new UpsertCompanySettingsRequest(
            "USD",
            1,
            "UTC",
            "yyyy-MM-dd",
            AllowOptionalAdjustmentPeriod: true,
            MarkInitialized: true));

        Assert.Equal("USD", savedSettings.BaseCurrencyCode);
        Assert.True(savedSettings.IsInitialized);

        var calendarService = new FiscalCalendarService(context);
        var fy2026 = await calendarService.CreateFiscalYearAsync(
            new CreateFiscalYearRequest("FY2026", new DateOnly(2026, 1, 1)));
        Assert.Equal(13, fy2026.Periods.Count);

        var conflict = await Assert.ThrowsAsync<OrganizationDomainException>(() =>
            calendarService.CreateFiscalYearAsync(
                new CreateFiscalYearRequest("FY2026-Overlap", new DateOnly(2026, 6, 1))));
        Assert.Equal(OrganizationErrorKind.Conflict, conflict.Kind);
    }

    [PostgresFact]
    public async Task NumberSequence_ConcurrentAllocations_AreUniqueAndMonotonic()
    {
        await using (var migrationContext = CreateContext())
        {
            await migrationContext.Database.MigrateAsync();
        }

        await using (var seedContext = CreateContext())
        {
            var seqService = new NumberSequenceService(seedContext, TimeProvider.System);
            await seqService.CreateSequenceAsync(new CreateNumberSequenceRequest(
                "INVOICE",
                "INV-",
                StartingNumber: 1,
                PaddingLength: 5,
                ResetPolicy: SequenceResetPolicy.Yearly));
        }

        const int concurrency = 16;
        var tasks = Enumerable.Range(0, concurrency).Select(async _ =>
        {
            await using var ctx = CreateContext();
            var svc = new NumberSequenceService(ctx, TimeProvider.System);
            return await svc.AllocateNextAsync("INVOICE", new DateOnly(2026, 5, 10));
        });

        var results = await Task.WhenAll(tasks);

        var sequenceValues = results.Select(r => r.SequenceValue).OrderBy(v => v).ToArray();
        Assert.Equal(Enumerable.Range(1, concurrency).Select(i => (long)i), sequenceValues);
        Assert.Equal(concurrency, results.Select(r => r.FormattedNumber).Distinct(StringComparer.Ordinal).Count());
    }

    private PostgresOrganizationDbContext CreateContext()
    {
        var builder = new DbContextOptionsBuilder<PostgresOrganizationDbContext>();
        ModuleDbContextOptions.Configure(
            builder,
            DatabaseProvider.PostgreSQL,
            _fixture.ConnectionString,
            OrganizationDbContext.SchemaName);
        return new PostgresOrganizationDbContext(builder.Options);
    }
}
