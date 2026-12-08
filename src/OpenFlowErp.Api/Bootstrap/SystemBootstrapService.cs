using Microsoft.Extensions.Options;
using OpenFlowErp.Modules.Accounting.Application;
using OpenFlowErp.Modules.Identity;
using OpenFlowErp.Modules.Identity.Security;
using OpenFlowErp.Modules.Organization.Application;

namespace OpenFlowErp.Api.Bootstrap;

/// <summary>
/// Idempotent, repeatable first-run bootstrap service that initializes baseline organization settings,
/// fiscal calendar, chart of accounts, document number sequences, and the initial administrator account
/// without overwriting existing user configuration.
/// </summary>
internal sealed class SystemBootstrapService
{
    private sealed record DefaultAccountSpec(
        string Code,
        string Name,
        string Type,
        string? ParentCode,
        bool IsControlAccount,
        string? ControlAccountType);

    private static readonly DefaultAccountSpec[] DefaultAccounts =
    [
        new("1000", "Assets", "Asset", null, false, null),
        new("1010", "Cash on Hand", "Asset", "1000", false, null),
        new("1020", "Bank Account", "Asset", "1000", false, null),
        new("1200", "Accounts Receivable", "Asset", "1000", true, "AccountsReceivable"),
        new("1500", "Input Tax Receivable", "Asset", "1000", false, null),

        new("2000", "Liabilities", "Liability", null, false, null),
        new("2100", "Accounts Payable", "Liability", "2000", true, "AccountsPayable"),
        new("2200", "Output Tax Payable", "Liability", "2000", false, null),

        new("3000", "Equity", "Equity", null, false, null),
        new("3100", "Retained Earnings", "Equity", "3000", false, null),

        new("4000", "Revenue", "Revenue", null, false, null),
        new("4100", "Sales Revenue", "Revenue", "4000", false, null),

        new("5000", "Expenses", "Expense", null, false, null),
        new("5100", "Purchases & Operating Expenses", "Expense", "5000", false, null)
    ];

    private static readonly (string DocumentType, string Prefix)[] DefaultNumberSequences =
    [
        ("JE", "JE-"),
        ("PO", "PO-"),
        ("SQ", "SQ-"),
        ("SO", "SO-"),
        ("SDN", "SDN-"),
        ("SINV", "SINV-"),
        ("PBILL", "PBILL-"),
        ("RCPT", "RCPT-"),
        ("PAY", "PAY-")
    ];

    private readonly OrganizationCompanyService _companyService;
    private readonly FiscalCalendarService _fiscalCalendarService;
    private readonly NumberSequenceService _numberSequenceService;
    private readonly AccountService _accountService;
    private readonly IServiceProvider _serviceProvider;
    private readonly BootstrapOptions _options;
    private readonly IdentityBootstrapOptions _identityBootstrapOptions;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SystemBootstrapService> _logger;

    public SystemBootstrapService(
        OrganizationCompanyService companyService,
        FiscalCalendarService fiscalCalendarService,
        NumberSequenceService numberSequenceService,
        AccountService accountService,
        IServiceProvider serviceProvider,
        IOptions<BootstrapOptions> options,
        IOptions<IdentityBootstrapOptions> identityBootstrapOptions,
        TimeProvider timeProvider,
        ILogger<SystemBootstrapService> logger)
    {
        _companyService = companyService;
        _fiscalCalendarService = fiscalCalendarService;
        _numberSequenceService = numberSequenceService;
        _accountService = accountService;
        _serviceProvider = serviceProvider;
        _options = options.Value;
        _identityBootstrapOptions = identityBootstrapOptions.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>
    /// Executes all first-run bootstrap steps idempotently. Existing records are never overwritten.
    /// </summary>
    public async Task RunAsync(CancellationToken ct = default)
    {
        _logger.LogInformation("Starting idempotent first-run system bootstrap.");

        await EnsureCompanySettingsAndProfileAsync(ct);
        await EnsureInitialFiscalYearAsync(ct);
        await EnsureDefaultChartOfAccountsAsync(ct);
        await EnsureDefaultNumberSequencesAsync(ct);
        await EnsureInitialAdministratorAsync(ct);

        _logger.LogInformation("Completed idempotent first-run system bootstrap.");
    }

    private async Task EnsureCompanySettingsAndProfileAsync(CancellationToken ct)
    {
        var existingSettings = await _companyService.GetSettingsAsync(ct);
        if (existingSettings is null)
        {
            var baseCurrency = string.IsNullOrWhiteSpace(_options.BaseCurrencyCode)
                ? "USD"
                : _options.BaseCurrencyCode.Trim().ToUpperInvariant();
            var startMonth = _options.FiscalYearStartMonth is >= 1 and <= 12
                ? _options.FiscalYearStartMonth
                : 1;
            var timezone = string.IsNullOrWhiteSpace(_options.DefaultTimezoneId)
                ? "UTC"
                : _options.DefaultTimezoneId.Trim();
            var dateFormat = string.IsNullOrWhiteSpace(_options.DateFormat)
                ? "yyyy-MM-dd"
                : _options.DateFormat.Trim();

            await _companyService.UpsertSettingsAsync(
                new UpsertCompanySettingsRequest(
                    baseCurrency,
                    startMonth,
                    timezone,
                    dateFormat,
                    _options.AllowOptionalAdjustmentPeriod,
                    MarkInitialized: true),
                ct);

            _logger.LogInformation(
                "Initialized default company settings (Currency={Currency}, FiscalYearStartMonth={StartMonth}, Timezone={Timezone}).",
                baseCurrency,
                startMonth,
                timezone);
        }

        if (!string.IsNullOrWhiteSpace(_options.CompanyLegalName))
        {
            var existingProfile = await _companyService.GetProfileAsync(ct);
            if (existingProfile is null)
            {
                var legalName = _options.CompanyLegalName.Trim();
                await _companyService.UpsertProfileAsync(
                    new UpsertCompanyProfileRequest(
                        legalName,
                        TradeName: null,
                        TaxId: null,
                        Email: null,
                        Phone: null,
                        Website: null,
                        AddressLine1: null,
                        AddressLine2: null,
                        City: null,
                        StateOrProvince: null,
                        PostalCode: null,
                        CountryCode: null),
                    ct);

                _logger.LogInformation("Initialized company profile for '{LegalName}'.", legalName);
            }
        }
    }

    private async Task EnsureInitialFiscalYearAsync(CancellationToken ct)
    {
        var existingYears = await _fiscalCalendarService.GetFiscalYearsAsync(ct);
        if (existingYears.Count > 0)
        {
            return;
        }

        var year = _options.InitialFiscalYear ?? _timeProvider.GetUtcNow().Year;
        var startMonth = _options.FiscalYearStartMonth is >= 1 and <= 12
            ? _options.FiscalYearStartMonth
            : 1;
        var startDate = new DateOnly(year, startMonth, 1);
        var name = $"FY{year}";

        await _fiscalCalendarService.CreateFiscalYearAsync(
            new CreateFiscalYearRequest(name, startDate),
            ct);

        _logger.LogInformation(
            "Initialized fiscal year '{FiscalYearName}' starting {StartDate}.",
            name,
            startDate);
    }

    private async Task EnsureDefaultChartOfAccountsAsync(CancellationToken ct)
    {
        var accountIdsByCode = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        var createdCount = 0;

        foreach (var spec in DefaultAccounts)
        {
            var existing = await _accountService.GetAccountByCodeAsync(spec.Code, ct);
            if (existing is not null)
            {
                accountIdsByCode[spec.Code] = existing.Id;
                continue;
            }

            Guid? parentId = null;
            if (spec.ParentCode is not null && accountIdsByCode.TryGetValue(spec.ParentCode, out var resolvedParentId))
            {
                parentId = resolvedParentId;
            }

            var created = await _accountService.CreateAccountAsync(
                new CreateAccountRequest(
                    spec.Code,
                    spec.Name,
                    Description: null,
                    spec.Type,
                    parentId,
                    spec.IsControlAccount,
                    spec.ControlAccountType),
                ct);

            accountIdsByCode[spec.Code] = created.Id;
            createdCount++;
        }

        if (createdCount > 0)
        {
            _logger.LogInformation("Seeded {Count} default chart of accounts entries.", createdCount);
        }
    }

    private async Task EnsureDefaultNumberSequencesAsync(CancellationToken ct)
    {
        var existingSequences = await _numberSequenceService.GetSequencesAsync(ct);
        var existingTypes = existingSequences
            .Select(s => s.DocumentType)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var createdCount = 0;
        foreach (var (documentType, prefix) in DefaultNumberSequences)
        {
            if (existingTypes.Contains(documentType))
            {
                continue;
            }

            await _numberSequenceService.CreateSequenceAsync(
                new CreateNumberSequenceRequest(documentType, prefix),
                ct);
            createdCount++;
        }

        if (createdCount > 0)
        {
            _logger.LogInformation("Seeded {Count} default document number sequences.", createdCount);
        }
    }

    private async Task EnsureInitialAdministratorAsync(CancellationToken ct)
    {
        if (!_identityBootstrapOptions.Enabled)
        {
            return;
        }

        await new IdentityModule().InitializeAsync(_serviceProvider, ct);
    }
}
