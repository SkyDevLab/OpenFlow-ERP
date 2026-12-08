using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Modules.Organization.Contracts;
using OpenFlowErp.Modules.Organization.Domain;
using OpenFlowErp.Modules.Organization.Persistence;

namespace OpenFlowErp.Modules.Organization.Application;

internal sealed class OrganizationCompanyService
{
    private readonly OrganizationDbContext _dbContext;

    public OrganizationCompanyService(OrganizationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<CompanyProfileDto?> GetProfileAsync(CancellationToken cancellationToken = default)
    {
        var profile = await _dbContext.CompanyProfiles.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        return profile is null ? null : MapProfile(profile);
    }

    public async Task<CompanyProfileDto> UpsertProfileAsync(
        UpsertCompanyProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var profile = await _dbContext.CompanyProfiles.FirstOrDefaultAsync(cancellationToken);
        if (profile is null)
        {
            profile = new CompanyProfile(
                request.LegalName,
                request.TradeName,
                request.TaxId,
                request.Email,
                request.Phone,
                request.Website,
                request.AddressLine1,
                request.AddressLine2,
                request.City,
                request.StateOrProvince,
                request.PostalCode,
                request.CountryCode);
            _dbContext.CompanyProfiles.Add(profile);
        }
        else
        {
            profile.Update(
                request.LegalName,
                request.TradeName,
                request.TaxId,
                request.Email,
                request.Phone,
                request.Website,
                request.AddressLine1,
                request.AddressLine2,
                request.City,
                request.StateOrProvince,
                request.PostalCode,
                request.CountryCode);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return MapProfile(profile);
    }

    public async Task<CompanySettingsDto?> GetSettingsAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _dbContext.CompanySettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        return settings is null ? null : MapSettings(settings);
    }

    public async Task<CompanySettingsDto> UpsertSettingsAsync(
        UpsertCompanySettingsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var settings = await _dbContext.CompanySettings.FirstOrDefaultAsync(cancellationToken);
        if (settings is null)
        {
            settings = new CompanySettings(
                request.BaseCurrencyCode,
                request.FiscalYearStartMonth,
                request.DefaultTimezoneId,
                request.DateFormat,
                request.AllowOptionalAdjustmentPeriod);
            if (request.MarkInitialized)
            {
                settings.MarkInitialized();
            }

            _dbContext.CompanySettings.Add(settings);
        }
        else
        {
            settings.Update(
                request.BaseCurrencyCode,
                request.FiscalYearStartMonth,
                request.DefaultTimezoneId,
                request.DateFormat,
                request.AllowOptionalAdjustmentPeriod);
            if (request.MarkInitialized)
            {
                settings.MarkInitialized();
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return MapSettings(settings);
    }

    private static CompanyProfileDto MapProfile(CompanyProfile p) =>
        new(
            p.Id,
            p.LegalName,
            p.TradeName,
            p.TaxId,
            p.Email,
            p.Phone,
            p.Website,
            p.AddressLine1,
            p.AddressLine2,
            p.City,
            p.StateOrProvince,
            p.PostalCode,
            p.CountryCode);

    private static CompanySettingsDto MapSettings(CompanySettings s) =>
        new(
            s.Id,
            s.BaseCurrencyCode,
            s.FiscalYearStartMonth,
            s.DefaultTimezoneId,
            s.DateFormat,
            s.AllowOptionalAdjustmentPeriod,
            s.IsInitialized);
}
