namespace OpenFlowErp.Api.Bootstrap;

/// <summary>
/// Configuration options for idempotent first-run system bootstrap (<c>Bootstrap</c> section).
/// </summary>
public sealed class BootstrapOptions
{
    public const string SectionName = "Bootstrap";

    /// <summary>
    /// When true, <see cref="SystemBootstrapService"/> runs automatically on application startup
    /// after database migrations and module initialization.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// ISO 4217 base currency code initialized when company settings do not yet exist.
    /// </summary>
    public string BaseCurrencyCode { get; set; } = "USD";

    /// <summary>
    /// 1-based month (1–12) in which the company's fiscal year starts when settings do not yet exist.
    /// </summary>
    public int FiscalYearStartMonth { get; set; } = 1;

    /// <summary>
    /// IANA or Windows timezone identifier used when company settings do not yet exist.
    /// </summary>
    public string DefaultTimezoneId { get; set; } = "UTC";

    /// <summary>
    /// Default date display format used when company settings do not yet exist.
    /// </summary>
    public string DateFormat { get; set; } = "yyyy-MM-dd";

    /// <summary>
    /// Whether newly created fiscal years include an optional adjustment period (Period 13).
    /// </summary>
    public bool AllowOptionalAdjustmentPeriod { get; set; } = true;

    /// <summary>
    /// Optional company legal name created when no company profile exists yet.
    /// </summary>
    public string? CompanyLegalName { get; set; }

    /// <summary>
    /// Optional calendar year for the initial fiscal year (defaults to the current UTC year).
    /// </summary>
    public int? InitialFiscalYear { get; set; }
}
