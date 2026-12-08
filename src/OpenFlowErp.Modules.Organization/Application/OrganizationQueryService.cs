using OpenFlowErp.Modules.Organization.Contracts;

namespace OpenFlowErp.Modules.Organization.Application;

internal sealed class OrganizationQueryService : IOrganizationQueryService
{
    private readonly OrganizationCompanyService _companyService;
    private readonly FiscalCalendarService _fiscalCalendarService;

    public OrganizationQueryService(
        OrganizationCompanyService companyService,
        FiscalCalendarService fiscalCalendarService)
    {
        _companyService = companyService;
        _fiscalCalendarService = fiscalCalendarService;
    }

    public Task<CompanyProfileDto?> GetCompanyProfileAsync(CancellationToken cancellationToken = default) =>
        _companyService.GetProfileAsync(cancellationToken);

    public Task<CompanySettingsDto?> GetCompanySettingsAsync(CancellationToken cancellationToken = default) =>
        _companyService.GetSettingsAsync(cancellationToken);

    public Task<FiscalPeriodDto?> GetFiscalPeriodForDateAsync(
        DateOnly date,
        CancellationToken cancellationToken = default) =>
        _fiscalCalendarService.GetPeriodForDateAsync(date, cancellationToken);

    public async Task<FiscalPeriodDto?> GetFiscalPeriodByIdAsync(
        Guid fiscalPeriodId,
        CancellationToken cancellationToken = default)
    {
        var years = await _fiscalCalendarService.GetFiscalYearsAsync(cancellationToken);
        return years.SelectMany(y => y.Periods).FirstOrDefault(p => p.Id == fiscalPeriodId);
    }
}
