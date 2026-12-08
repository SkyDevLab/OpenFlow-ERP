using OpenFlowErp.Modules.Organization.Domain;

namespace OpenFlowErp.Tests.Unit;

public sealed class OrganizationDomainTests
{
    [Fact]
    public void CompanyProfile_ValidatesCountryCodeAndLegalName()
    {
        var profile = new CompanyProfile("Acme Corp", countryCode: "us");
        Assert.Equal("Acme Corp", profile.LegalName);
        Assert.Equal("US", profile.CountryCode);

        Assert.Throws<OrganizationDomainException>(() => new CompanyProfile("   "));
        Assert.Throws<OrganizationDomainException>(() => new CompanyProfile("Acme", countryCode: "USA"));
    }

    [Fact]
    public void CompanySettings_RejectsCurrencyOrStartMonthChangeAfterInitialization()
    {
        var settings = new CompanySettings("usd", 1, "UTC", "yyyy-MM-dd", allowOptionalAdjustmentPeriod: true);
        Assert.Equal("USD", settings.BaseCurrencyCode);

        settings.Update("EUR", 4, "UTC", "yyyy-MM-dd", allowOptionalAdjustmentPeriod: false);
        Assert.Equal("EUR", settings.BaseCurrencyCode);
        Assert.Equal(4, settings.FiscalYearStartMonth);

        settings.MarkInitialized();

        var currencyEx = Assert.Throws<OrganizationDomainException>(() =>
            settings.Update("USD", 4, "UTC", "yyyy-MM-dd", allowOptionalAdjustmentPeriod: false));
        Assert.Equal(OrganizationErrorKind.Conflict, currencyEx.Kind);

        var monthEx = Assert.Throws<OrganizationDomainException>(() =>
            settings.Update("EUR", 1, "UTC", "yyyy-MM-dd", allowOptionalAdjustmentPeriod: false));
        Assert.Equal(OrganizationErrorKind.Conflict, monthEx.Kind);

        // Mutable non-structural settings can still be updated after initialization.
        settings.Update("EUR", 4, "UTC", "dd/MM/yyyy", allowOptionalAdjustmentPeriod: true);
        Assert.Equal("dd/MM/yyyy", settings.DateFormat);
        Assert.True(settings.AllowOptionalAdjustmentPeriod);
    }

    [Fact]
    public void CompanySettings_ValidatesCurrencyMonthAndTimezone()
    {
        Assert.Throws<OrganizationDomainException>(() =>
            new CompanySettings("US", 1, "UTC", "yyyy-MM-dd", true));
        Assert.Throws<OrganizationDomainException>(() =>
            new CompanySettings("USD", 13, "UTC", "yyyy-MM-dd", true));
        Assert.Throws<OrganizationDomainException>(() =>
            new CompanySettings("USD", 1, "Invalid/Timezone_Does_Not_Exist", "yyyy-MM-dd", true));
    }

    [Fact]
    public void FiscalYear_CreatesTwelveMonthlyPeriodsPlusOptionalAdjustmentPeriod()
    {
        var fyWithAdj = FiscalYear.CreateWithMonthlyPeriods("FY2026", new DateOnly(2026, 1, 1), includeAdjustmentPeriod: true);
        Assert.Equal(new DateOnly(2026, 12, 31), fyWithAdj.EndDate);
        Assert.Equal(13, fyWithAdj.Periods.Count);

        var p13 = fyWithAdj.Periods.Single(p => p.PeriodNumber == 13);
        Assert.True(p13.IsAdjustmentPeriod);
        Assert.Equal(new DateOnly(2026, 12, 31), p13.StartDate);
        Assert.Equal(new DateOnly(2026, 12, 31), p13.EndDate);

        var fyWithoutAdj = FiscalYear.CreateWithMonthlyPeriods("FY2027", new DateOnly(2027, 1, 1), includeAdjustmentPeriod: false);
        Assert.Equal(12, fyWithoutAdj.Periods.Count);
        Assert.DoesNotContain(fyWithoutAdj.Periods, p => p.IsAdjustmentPeriod);
    }

    [Fact]
    public void FiscalYear_RequiresDayOneStartAndHardClosedPeriodsBeforeClosing()
    {
        Assert.Throws<OrganizationDomainException>(() =>
            FiscalYear.CreateWithMonthlyPeriods("BadFY", new DateOnly(2026, 1, 15), includeAdjustmentPeriod: false));

        var fy = FiscalYear.CreateWithMonthlyPeriods("FY2026", new DateOnly(2026, 1, 1), includeAdjustmentPeriod: false);
        var first = fy.Periods.First();

        first.SoftClose();
        Assert.Equal(FiscalPeriodStatus.SoftClosed, first.Status);
        first.Reopen();
        Assert.Equal(FiscalPeriodStatus.Open, first.Status);

        Assert.Throws<OrganizationDomainException>(() => fy.Close());

        foreach (var period in fy.Periods)
        {
            period.HardClose();
        }

        Assert.Throws<OrganizationDomainException>(() => first.Reopen());
        Assert.Throws<OrganizationDomainException>(() => first.SoftClose());

        fy.Close();
        Assert.Equal(FiscalYearStatus.Closed, fy.Status);
    }

    [Fact]
    public void NumberSequence_NormalizesAndFormatsCorrectly()
    {
        var seq = new NumberSequence("sales_order", "SO-", startingNumber: 1, paddingLength: 5, SequenceResetPolicy.Yearly);
        Assert.Equal("SALES_ORDER", seq.DocumentType);
        Assert.Equal("SO-2026-00042", NumberSequence.Format(seq.Prefix, 42, seq.PaddingLength, seq.ResetPolicy, 2026));
        Assert.Equal("INV-0007", NumberSequence.Format("INV-", 7, 4, SequenceResetPolicy.None, 2026));
    }

    [Fact]
    public void NumberSequence_PreservesStartingNumberAboveOneAndNullLastResetYear()
    {
        var seq = new NumberSequence("invoice", "INV-", startingNumber: 500, paddingLength: 6, SequenceResetPolicy.Yearly);
        Assert.Equal(500, seq.NextNumber);
        Assert.Null(seq.LastResetYear);

        Assert.Throws<OrganizationDomainException>(() =>
            new NumberSequence("invoice", "INV-", startingNumber: 0, paddingLength: 6, SequenceResetPolicy.Yearly));
    }
}
