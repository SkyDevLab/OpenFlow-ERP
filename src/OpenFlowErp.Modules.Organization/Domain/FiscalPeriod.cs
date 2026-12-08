using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Organization.Domain;

public enum FiscalPeriodStatus
{
    Open = 0,
    SoftClosed = 1,
    HardClosed = 2
}

public sealed class FiscalPeriod : EntityBase
{
    private FiscalPeriod()
    {
    }

    internal FiscalPeriod(
        Guid fiscalYearId,
        int periodNumber,
        string name,
        DateOnly startDate,
        DateOnly endDate,
        bool isAdjustmentPeriod)
    {
        if (fiscalYearId == Guid.Empty)
        {
            throw new OrganizationDomainException("FiscalYearId is required.");
        }

        if (periodNumber is < 1 or > 13)
        {
            throw new OrganizationDomainException("Period number must be between 1 and 13.");
        }

        if (periodNumber == 13 && !isAdjustmentPeriod)
        {
            throw new OrganizationDomainException("Period 13 must be marked as an adjustment period.");
        }

        if (endDate < startDate)
        {
            throw new OrganizationDomainException("Period end date cannot precede start date.");
        }

        FiscalYearId = fiscalYearId;
        PeriodNumber = periodNumber;
        Name = name;
        StartDate = startDate;
        EndDate = endDate;
        IsAdjustmentPeriod = isAdjustmentPeriod;
        Status = FiscalPeriodStatus.Open;
        Version = 1L;
    }

    public Guid FiscalYearId { get; private set; }

    public int PeriodNumber { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public DateOnly StartDate { get; private set; }

    public DateOnly EndDate { get; private set; }

    public bool IsAdjustmentPeriod { get; private set; }

    public FiscalPeriodStatus Status { get; private set; }

    public long Version { get; private set; }

    public void SoftClose()
    {
        if (Status == FiscalPeriodStatus.HardClosed)
        {
            throw new OrganizationDomainException(
                "A hard-closed fiscal period cannot be soft-closed.",
                OrganizationErrorKind.Conflict);
        }

        if (Status == FiscalPeriodStatus.SoftClosed)
        {
            return;
        }

        Status = FiscalPeriodStatus.SoftClosed;
        Version++;
    }

    public void HardClose()
    {
        if (Status == FiscalPeriodStatus.HardClosed)
        {
            return;
        }

        Status = FiscalPeriodStatus.HardClosed;
        Version++;
    }

    public void Reopen()
    {
        if (Status == FiscalPeriodStatus.HardClosed)
        {
            throw new OrganizationDomainException(
                "A hard-closed fiscal period cannot be reopened.",
                OrganizationErrorKind.Conflict);
        }

        if (Status == FiscalPeriodStatus.Open)
        {
            return;
        }

        Status = FiscalPeriodStatus.Open;
        Version++;
    }
}
