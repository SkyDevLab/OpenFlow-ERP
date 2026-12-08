namespace OpenFlowErp.Modules.Organization.Contracts;

public sealed record CompanyProfileDto(
    Guid Id,
    string LegalName,
    string? TradeName,
    string? TaxId,
    string? Email,
    string? Phone,
    string? Website,
    string? AddressLine1,
    string? AddressLine2,
    string? City,
    string? StateOrProvince,
    string? PostalCode,
    string? CountryCode);

public sealed record CompanySettingsDto(
    Guid Id,
    string BaseCurrencyCode,
    int FiscalYearStartMonth,
    string DefaultTimezoneId,
    string DateFormat,
    bool AllowOptionalAdjustmentPeriod,
    bool IsInitialized);

public sealed record FiscalPeriodDto(
    Guid Id,
    Guid FiscalYearId,
    int PeriodNumber,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate,
    bool IsAdjustmentPeriod,
    string Status);

public sealed record AllocatedDocumentNumber(
    string DocumentType,
    string FormattedNumber,
    long SequenceValue);

public interface IOrganizationQueryService
{
    Task<CompanyProfileDto?> GetCompanyProfileAsync(CancellationToken cancellationToken = default);

    Task<CompanySettingsDto?> GetCompanySettingsAsync(CancellationToken cancellationToken = default);

    Task<FiscalPeriodDto?> GetFiscalPeriodForDateAsync(DateOnly date, CancellationToken cancellationToken = default);

    Task<FiscalPeriodDto?> GetFiscalPeriodByIdAsync(Guid fiscalPeriodId, CancellationToken cancellationToken = default) =>
        Task.FromResult<FiscalPeriodDto?>(null);
}

public interface INumberSequenceService
{
    Task<AllocatedDocumentNumber> AllocateNextAsync(
        string documentType,
        DateOnly? documentDate = null,
        CancellationToken cancellationToken = default);
}
