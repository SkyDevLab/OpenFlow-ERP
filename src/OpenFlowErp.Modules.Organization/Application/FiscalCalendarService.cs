using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Modules.Organization.Contracts;
using OpenFlowErp.Modules.Organization.Domain;
using OpenFlowErp.Modules.Organization.Persistence;

namespace OpenFlowErp.Modules.Organization.Application;

internal sealed class FiscalCalendarService
{
    private readonly OrganizationDbContext _dbContext;

    public FiscalCalendarService(OrganizationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<FiscalYearDto>> GetFiscalYearsAsync(CancellationToken cancellationToken = default)
    {
        var years = await _dbContext.FiscalYears
            .AsNoTracking()
            .Include(y => y.Periods)
            .OrderByDescending(y => y.StartDate)
            .ToListAsync(cancellationToken);

        return years.Select(MapFiscalYear).ToList();
    }

    public async Task<FiscalYearDto?> GetFiscalYearByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var year = await _dbContext.FiscalYears
            .AsNoTracking()
            .Include(y => y.Periods)
            .FirstOrDefaultAsync(y => y.Id == id, cancellationToken);

        return year is null ? null : MapFiscalYear(year);
    }

    public async Task<FiscalYearDto> CreateFiscalYearAsync(
        CreateFiscalYearRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var settings = await _dbContext.CompanySettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var includeAdjustment = request.IncludeAdjustmentPeriod ?? settings?.AllowOptionalAdjustmentPeriod ?? true;

        var fiscalYear = FiscalYear.CreateWithMonthlyPeriods(
            request.Name,
            request.StartDate,
            includeAdjustment);

        var nameExists = await _dbContext.FiscalYears
            .AnyAsync(y => y.Name == fiscalYear.Name, cancellationToken);
        if (nameExists)
        {
            throw new OrganizationDomainException(
                $"Fiscal year '{fiscalYear.Name}' already exists.",
                OrganizationErrorKind.Conflict);
        }

        var overlaps = await _dbContext.FiscalYears
            .AnyAsync(
                y => y.StartDate <= fiscalYear.EndDate && y.EndDate >= fiscalYear.StartDate,
                cancellationToken);
        if (overlaps)
        {
            throw new OrganizationDomainException(
                $"Fiscal year '{fiscalYear.Name}' overlaps an existing fiscal year.",
                OrganizationErrorKind.Conflict);
        }

        _dbContext.FiscalYears.Add(fiscalYear);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return MapFiscalYear(fiscalYear);
    }

    public async Task<FiscalPeriodDto?> GetPeriodForDateAsync(
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        var period = await _dbContext.FiscalPeriods
            .AsNoTracking()
            .Where(p => !p.IsAdjustmentPeriod && p.StartDate <= date && p.EndDate >= date)
            .FirstOrDefaultAsync(cancellationToken);

        return period is null ? null : MapPeriod(period);
    }

    public async Task<FiscalPeriodDto> SoftClosePeriodAsync(Guid periodId, CancellationToken cancellationToken = default) =>
        await TransitionPeriodAsync(periodId, p => p.SoftClose(), cancellationToken);

    public async Task<FiscalPeriodDto> HardClosePeriodAsync(Guid periodId, CancellationToken cancellationToken = default) =>
        await TransitionPeriodAsync(periodId, p => p.HardClose(), cancellationToken);

    public async Task<FiscalPeriodDto> ReopenPeriodAsync(Guid periodId, CancellationToken cancellationToken = default)
    {
        var period = await _dbContext.FiscalPeriods.FirstOrDefaultAsync(p => p.Id == periodId, cancellationToken)
            ?? throw new OrganizationDomainException("Fiscal period not found.", OrganizationErrorKind.NotFound);

        var year = await _dbContext.FiscalYears.AsNoTracking()
            .FirstOrDefaultAsync(y => y.Id == period.FiscalYearId, cancellationToken);
        if (year?.Status == FiscalYearStatus.Closed)
        {
            throw new OrganizationDomainException(
                "Cannot reopen a period belonging to a closed fiscal year.",
                OrganizationErrorKind.Conflict);
        }

        period.Reopen();
        await _dbContext.SaveChangesAsync(cancellationToken);
        return MapPeriod(period);
    }

    public async Task<FiscalYearDto> CloseFiscalYearAsync(Guid fiscalYearId, CancellationToken cancellationToken = default)
    {
        var year = await _dbContext.FiscalYears
            .Include(y => y.Periods)
            .FirstOrDefaultAsync(y => y.Id == fiscalYearId, cancellationToken)
            ?? throw new OrganizationDomainException("Fiscal year not found.", OrganizationErrorKind.NotFound);

        year.Close();
        await _dbContext.SaveChangesAsync(cancellationToken);
        return MapFiscalYear(year);
    }

    private async Task<FiscalPeriodDto> TransitionPeriodAsync(
        Guid periodId,
        Action<FiscalPeriod> action,
        CancellationToken cancellationToken)
    {
        var period = await _dbContext.FiscalPeriods.FirstOrDefaultAsync(p => p.Id == periodId, cancellationToken)
            ?? throw new OrganizationDomainException("Fiscal period not found.", OrganizationErrorKind.NotFound);

        action(period);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return MapPeriod(period);
    }

    private static FiscalYearDto MapFiscalYear(FiscalYear y) =>
        new(
            y.Id,
            y.Name,
            y.StartDate,
            y.EndDate,
            y.Status.ToString(),
            y.Periods.OrderBy(p => p.PeriodNumber).Select(MapPeriod).ToList());

    private static FiscalPeriodDto MapPeriod(FiscalPeriod p) =>
        new(
            p.Id,
            p.FiscalYearId,
            p.PeriodNumber,
            p.Name,
            p.StartDate,
            p.EndDate,
            p.IsAdjustmentPeriod,
            p.Status.ToString());
}
