using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenFlowErp.Core.AI;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Organization.Domain;
using OpenFlowErp.Modules.Organization.Persistence;

namespace OpenFlowErp.Modules.Organization.AI;

internal sealed class OrganizationAiIntegration : IAiModuleMetadataProvider, IModuleQueryHandler
{
    public const string IntentFiscalStatus = "organization_fiscal_status";

    private static readonly HashSet<string> SupportedIntentIds = new(StringComparer.OrdinalIgnoreCase)
    {
        IntentFiscalStatus
    };

    private readonly IServiceProvider _serviceProvider;
    private readonly bool _isEnabled;

    public OrganizationAiIntegration(IServiceProvider serviceProvider, IOptions<DatabaseOptions> databaseOptions)
    {
        _serviceProvider = serviceProvider;
        _isEnabled = databaseOptions.Value.Provider == DatabaseProvider.PostgreSQL;
    }

    private OrganizationDbContext _dbContext => _serviceProvider.GetRequiredService<OrganizationDbContext>();

    public string ModuleId => OrganizationPermissions.ModuleName;

    public bool CanHandle(string intent) =>
        !string.IsNullOrWhiteSpace(intent) && SupportedIntentIds.Contains(intent.Trim());

    public ModuleMetadata GetMetadata() =>
        new(
            ModuleId: OrganizationPermissions.ModuleName,
            ModuleName: "Organization & Fiscal Calendar",
            IsEnabled: _isEnabled,
            Description: "Company profile, base currency settings, fiscal years, and accounting periods.",
            BusinessTerms:
            [
                "organization",
                "company settings",
                "base currency",
                "fiscal year",
                "fiscal period",
                "fiscal calendar",
                "accounting period",
                "open period"
            ],
            Entities:
            [
                new(
                    Name: "CompanySettings",
                    Description: "Global company configuration including base currency and fiscal year start month.",
                    QueryableFields: ["BaseCurrencyCode", "FiscalYearStartMonth", "DefaultTimezoneId", "IsInitialized"],
                    Relationships: []),
                new(
                    Name: "FiscalYear",
                    Description: "Fiscal years with start/end dates and Open/Closed status.",
                    QueryableFields: ["Name", "StartDate", "EndDate", "Status"],
                    Relationships: ["FiscalPeriod"]),
                new(
                    Name: "FiscalPeriod",
                    Description: "Monthly or adjustment accounting periods with Open, SoftClosed, or HardClosed status.",
                    QueryableFields: ["PeriodNumber", "Name", "StartDate", "EndDate", "Status", "IsAdjustmentPeriod"],
                    Relationships: ["FiscalYear"])
            ],
            SupportedIntents:
            [
                new(
                    IntentId: IntentFiscalStatus,
                    Description: "Current company base currency, open fiscal years, and fiscal period statuses.",
                    RequiredPermission: OrganizationPermissions.FiscalCalendarRead,
                    Synonyms: ["fiscal status", "fiscal calendar", "open periods", "current fiscal year", "base currency", "accounting periods"],
                    ExampleQuestions:
                    [
                        "What is our current fiscal calendar status?",
                        "Which fiscal periods are open?",
                        "What is our company base currency and open fiscal year?"
                    ],
                    AllowedFilters: ["status"],
                    AllowedGroupByFields: [])
            ],
            BusinessRules:
            [
                "Transactions can only be posted into Open fiscal periods.",
                "All fiscal periods must be HardClosed before closing a fiscal year."
            ]);

    public Task<AiResponseData> ExecuteAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(context);

        return plan.Intent.Trim().ToLowerInvariant() switch
        {
            IntentFiscalStatus => ExecuteFiscalStatusAsync(plan, context, cancellationToken),
            _ => throw new InvalidOperationException($"Unsupported organization AI intent '{plan.Intent}'.")
        };
    }

    private async Task<AiResponseData> ExecuteFiscalStatusAsync(
        QueryPlan plan,
        AssistantContext context,
        CancellationToken cancellationToken)
    {
        var settings = await _dbContext.CompanySettings
            .AsNoTracking()
            .Select(s => new
            {
                s.BaseCurrencyCode,
                s.FiscalYearStartMonth,
                s.DefaultTimezoneId,
                s.IsInitialized
            })
            .FirstOrDefaultAsync(cancellationToken);

        var fiscalYears = await _dbContext.FiscalYears
            .AsNoTracking()
            .Select(y => new
            {
                y.Id,
                y.Name,
                y.StartDate,
                y.EndDate,
                y.Status
            })
            .OrderByDescending(y => y.StartDate)
            .ToListAsync(cancellationToken);

        var periods = await _dbContext.FiscalPeriods
            .AsNoTracking()
            .Select(p => new
            {
                p.FiscalYearId,
                p.PeriodNumber,
                p.Name,
                p.StartDate,
                p.EndDate,
                p.Status,
                p.IsAdjustmentPeriod
            })
            .ToListAsync(cancellationToken);

        var baseCurrency = settings?.BaseCurrencyCode ?? context.CurrencyCode;
        var openYears = fiscalYears.Where(y => y.Status == FiscalYearStatus.Open).ToList();
        var openPeriods = periods.Where(p => p.Status == FiscalPeriodStatus.Open).ToList();
        var currentPeriod = periods.FirstOrDefault(p =>
            !p.IsAdjustmentPeriod && p.StartDate <= context.TodayUtc && p.EndDate >= context.TodayUtc);

        var statusFilter = GetFilterValue(plan, "status");
        var yearLookup = fiscalYears.ToDictionary(y => y.Id);

        var combined = periods
            .Where(p => yearLookup.ContainsKey(p.FiscalYearId))
            .Select(p => new
            {
                Year = yearLookup[p.FiscalYearId],
                Period = p
            })
            .Where(x => openYears.Count == 0 || x.Year.Status == FiscalYearStatus.Open)
            .ToList();

        if (!string.IsNullOrWhiteSpace(statusFilter)
            && Enum.TryParse<FiscalPeriodStatus>(statusFilter, ignoreCase: true, out var parsedStatus))
        {
            combined = combined
                .Where(x => x.Period.Status == parsedStatus)
                .ToList();
        }

        var limit = ResolveLimit(plan.Limit, context.MaxRows);
        var rows = combined
            .OrderByDescending(x => x.Year.StartDate)
            .ThenBy(x => x.Period.PeriodNumber)
            .Take(limit)
            .Select(x => (IReadOnlyList<string>)
            [
                x.Year.Name,
                x.Year.Status.ToString(),
                x.Period.Name,
                x.Period.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                x.Period.EndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                x.Period.Status.ToString()
            ])
            .ToList();

        var currentPeriodText = currentPeriod is null
            ? "No period covers today's date"
            : $"Current period: {currentPeriod.Name} ({currentPeriod.Status})";

        var summary = fiscalYears.Count == 0
            ? $"Base currency is {baseCurrency}. No fiscal years have been configured yet."
            : $"Base currency: {baseCurrency}. {openYears.Count} open fiscal year(s), {openPeriods.Count} open period(s). {currentPeriodText}.";

        return new AiResponseData(
            Type: AiResponseType.Table,
            Summary: summary,
            Metric: new AiMetricData(
                Label: "Base Currency",
                Value: baseCurrency,
                Subtext: $"{openYears.Count} open year(s), {openPeriods.Count} open period(s)",
                Unit: baseCurrency),
            Table: new AiTableData(
                Columns: ["Fiscal Year", "Year Status", "Period", "Start Date", "End Date", "Period Status"],
                Rows: rows,
                TotalCount: combined.Count),
            ActionUrl: "/organization/fiscal-calendar",
            ActionLabel: "Open Fiscal Calendar");
    }

    private static string? GetFilterValue(QueryPlan plan, params string[] fieldNames)
    {
        foreach (var filter in plan.Filters)
        {
            if (fieldNames.Any(f => string.Equals(filter.Field, f, StringComparison.OrdinalIgnoreCase))
                && !string.IsNullOrWhiteSpace(filter.Value))
            {
                return filter.Value.Trim();
            }
        }

        return null;
    }

    private static int ResolveLimit(int? requestedLimit, int maxRows)
    {
        var clampedMax = Math.Max(1, maxRows);
        return requestedLimit.HasValue
            ? Math.Clamp(requestedLimit.Value, 1, clampedMax)
            : clampedMax;
    }
}
