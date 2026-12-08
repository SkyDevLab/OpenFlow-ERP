using System.Text.RegularExpressions;
using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Organization.Domain;

public sealed partial class CompanySettings : EntityBase
{
    private CompanySettings()
    {
    }

    public CompanySettings(
        string baseCurrencyCode,
        int fiscalYearStartMonth,
        string defaultTimezoneId,
        string dateFormat,
        bool allowOptionalAdjustmentPeriod)
    {
        BaseCurrencyCode = NormalizeCurrency(baseCurrencyCode);
        FiscalYearStartMonth = ValidateMonth(fiscalYearStartMonth);
        DefaultTimezoneId = ValidateTimezone(defaultTimezoneId);
        DateFormat = ValidateDateFormat(dateFormat);
        AllowOptionalAdjustmentPeriod = allowOptionalAdjustmentPeriod;
        IsInitialized = false;
        Version = 1L;
    }

    public string BaseCurrencyCode { get; private set; } = string.Empty;

    public int FiscalYearStartMonth { get; private set; }

    public string DefaultTimezoneId { get; private set; } = string.Empty;

    public string DateFormat { get; private set; } = string.Empty;

    public bool AllowOptionalAdjustmentPeriod { get; private set; }

    public bool IsInitialized { get; private set; }

    public long Version { get; private set; }

    public void Update(
        string baseCurrencyCode,
        int fiscalYearStartMonth,
        string defaultTimezoneId,
        string dateFormat,
        bool allowOptionalAdjustmentPeriod)
    {
        var normalizedCurrency = NormalizeCurrency(baseCurrencyCode);
        if (IsInitialized && !string.Equals(BaseCurrencyCode, normalizedCurrency, StringComparison.Ordinal))
        {
            throw new OrganizationDomainException(
                "Base currency cannot be changed after company settings are initialized.",
                OrganizationErrorKind.Conflict);
        }

        var validatedMonth = ValidateMonth(fiscalYearStartMonth);
        if (IsInitialized && FiscalYearStartMonth != validatedMonth)
        {
            throw new OrganizationDomainException(
                "Fiscal year start month cannot be changed after company settings are initialized.",
                OrganizationErrorKind.Conflict);
        }

        BaseCurrencyCode = normalizedCurrency;
        FiscalYearStartMonth = validatedMonth;
        DefaultTimezoneId = ValidateTimezone(defaultTimezoneId);
        DateFormat = ValidateDateFormat(dateFormat);
        AllowOptionalAdjustmentPeriod = allowOptionalAdjustmentPeriod;
        Version++;
    }

    public void MarkInitialized()
    {
        if (!IsInitialized)
        {
            IsInitialized = true;
            Version++;
        }
    }

    private static string NormalizeCurrency(string currencyCode)
    {
        if (string.IsNullOrWhiteSpace(currencyCode))
        {
            throw new OrganizationDomainException("Base currency code is required.");
        }

        var normalized = currencyCode.Trim().ToUpperInvariant();
        if (!CurrencyCodeRegex().IsMatch(normalized))
        {
            throw new OrganizationDomainException("Base currency code must be a 3-letter ISO 4217 code.");
        }

        return normalized;
    }

    private static int ValidateMonth(int month)
    {
        if (month is < 1 or > 12)
        {
            throw new OrganizationDomainException("Fiscal year start month must be between 1 and 12.");
        }

        return month;
    }

    private static string ValidateTimezone(string timezoneId)
    {
        if (string.IsNullOrWhiteSpace(timezoneId))
        {
            throw new OrganizationDomainException("Default timezone is required.");
        }

        var trimmed = timezoneId.Trim();
        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(trimmed);
        }
        catch (TimeZoneNotFoundException)
        {
            throw new OrganizationDomainException($"Timezone '{trimmed}' is not valid.");
        }
        catch (InvalidTimeZoneException)
        {
            throw new OrganizationDomainException($"Timezone '{trimmed}' is not valid.");
        }

        return trimmed;
    }

    private static string ValidateDateFormat(string dateFormat)
    {
        if (string.IsNullOrWhiteSpace(dateFormat))
        {
            throw new OrganizationDomainException("Date format is required.");
        }

        var trimmed = dateFormat.Trim();
        if (trimmed.Length > 32)
        {
            throw new OrganizationDomainException("Date format must not exceed 32 characters.");
        }

        return trimmed;
    }

    [GeneratedRegex("^[A-Z]{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex CurrencyCodeRegex();
}
