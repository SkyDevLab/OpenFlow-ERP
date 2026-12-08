using System.Globalization;
using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Organization.Domain;

public enum FiscalYearStatus
{
    Open = 0,
    Closed = 1
}

public sealed class FiscalYear : EntityBase
{
    private readonly List<FiscalPeriod> _periods = [];

    private FiscalYear()
    {
    }

    private FiscalYear(string name, DateOnly startDate, DateOnly endDate)
    {
        Name = name;
        StartDate = startDate;
        EndDate = endDate;
        Status = FiscalYearStatus.Open;
        Version = 1L;
    }

    public string Name { get; private set; } = string.Empty;

    public DateOnly StartDate { get; private set; }

    public DateOnly EndDate { get; private set; }

    public FiscalYearStatus Status { get; private set; }

    public long Version { get; private set; }

    public IReadOnlyCollection<FiscalPeriod> Periods => _periods.AsReadOnly();

    public static FiscalYear CreateWithMonthlyPeriods(
        string name,
        DateOnly startDate,
        bool includeAdjustmentPeriod)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new OrganizationDomainException("Fiscal year name is required.");
        }

        if (startDate.Day != 1)
        {
            throw new OrganizationDomainException("Fiscal year must start on the first day of a month.");
        }

        var trimmedName = name.Trim();
        var endDate = startDate.AddYears(1).AddDays(-1);
        var fiscalYear = new FiscalYear(trimmedName, startDate, endDate);

        for (var i = 0; i < 12; i++)
        {
            var periodStart = startDate.AddMonths(i);
            var periodEnd = periodStart.AddMonths(1).AddDays(-1);
            var periodName = periodStart.ToString("yyyy-MM", CultureInfo.InvariantCulture);

            fiscalYear._periods.Add(new FiscalPeriod(
                fiscalYear.Id,
                i + 1,
                periodName,
                periodStart,
                periodEnd,
                isAdjustmentPeriod: false));
        }

        if (includeAdjustmentPeriod)
        {
            fiscalYear._periods.Add(new FiscalPeriod(
                fiscalYear.Id,
                13,
                $"{trimmedName}-ADJ",
                endDate,
                endDate,
                isAdjustmentPeriod: true));
        }

        return fiscalYear;
    }

    public void Close()
    {
        if (Status == FiscalYearStatus.Closed)
        {
            return;
        }

        if (_periods.Any(p => p.Status != FiscalPeriodStatus.HardClosed))
        {
            throw new OrganizationDomainException(
                "All fiscal periods must be hard-closed before closing the fiscal year.",
                OrganizationErrorKind.Conflict);
        }

        Status = FiscalYearStatus.Closed;
        Version++;
    }
}
