using OpenFlowErp.Modules.Organization.Domain;

namespace OpenFlowErp.Modules.Organization.Application;

public sealed record UpsertCompanyProfileRequest(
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

public sealed record UpsertCompanySettingsRequest(
    string BaseCurrencyCode,
    int FiscalYearStartMonth,
    string DefaultTimezoneId,
    string DateFormat,
    bool AllowOptionalAdjustmentPeriod,
    bool MarkInitialized = false);

public sealed record CreateFiscalYearRequest(
    string Name,
    DateOnly StartDate,
    bool? IncludeAdjustmentPeriod = null);

public sealed record FiscalYearDto(
    Guid Id,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate,
    string Status,
    IReadOnlyList<Contracts.FiscalPeriodDto> Periods);

public sealed record CreateNumberSequenceRequest(
    string DocumentType,
    string Prefix,
    long StartingNumber = 1,
    int PaddingLength = 5,
    SequenceResetPolicy ResetPolicy = SequenceResetPolicy.Yearly);

public sealed record UpdateNumberSequenceRequest(
    string Prefix,
    int PaddingLength = 5,
    SequenceResetPolicy ResetPolicy = SequenceResetPolicy.Yearly);

public sealed record NumberSequenceDto(
    Guid Id,
    string DocumentType,
    string Prefix,
    long NextNumber,
    int PaddingLength,
    string ResetPolicy,
    int? LastResetYear);

public sealed record AllocateNumberRequest(DateOnly? DocumentDate = null);
