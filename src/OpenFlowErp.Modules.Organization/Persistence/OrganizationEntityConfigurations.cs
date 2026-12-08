using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenFlowErp.Modules.Organization.Domain;

namespace OpenFlowErp.Modules.Organization.Persistence;

internal sealed class CompanyProfileConfiguration : IEntityTypeConfiguration<CompanyProfile>
{
    public void Configure(EntityTypeBuilder<CompanyProfile> builder)
    {
        builder.ToTable("company_profiles");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.LegalName).IsRequired().HasMaxLength(200);
        builder.Property(p => p.TradeName).HasMaxLength(200);
        builder.Property(p => p.TaxId).HasMaxLength(64);
        builder.Property(p => p.Email).HasMaxLength(256);
        builder.Property(p => p.Phone).HasMaxLength(50);
        builder.Property(p => p.Website).HasMaxLength(256);
        builder.Property(p => p.AddressLine1).HasMaxLength(200);
        builder.Property(p => p.AddressLine2).HasMaxLength(200);
        builder.Property(p => p.City).HasMaxLength(100);
        builder.Property(p => p.StateOrProvince).HasMaxLength(100);
        builder.Property(p => p.PostalCode).HasMaxLength(32);
        builder.Property(p => p.CountryCode).HasMaxLength(2);
        builder.Property(p => p.Version).IsRequired().IsConcurrencyToken();
    }
}

internal sealed class CompanySettingsConfiguration : IEntityTypeConfiguration<CompanySettings>
{
    public void Configure(EntityTypeBuilder<CompanySettings> builder)
    {
        builder.ToTable("company_settings", t =>
            t.HasCheckConstraint(
                "CK_company_settings_fiscal_month",
                "\"FiscalYearStartMonth\" >= 1 AND \"FiscalYearStartMonth\" <= 12"));

        builder.HasKey(s => s.Id);

        builder.Property(s => s.BaseCurrencyCode).IsRequired().HasMaxLength(3);
        builder.Property(s => s.FiscalYearStartMonth).IsRequired();
        builder.Property(s => s.DefaultTimezoneId).IsRequired().HasMaxLength(100);
        builder.Property(s => s.DateFormat).IsRequired().HasMaxLength(32);
        builder.Property(s => s.AllowOptionalAdjustmentPeriod).IsRequired();
        builder.Property(s => s.IsInitialized).IsRequired();
        builder.Property(s => s.Version).IsRequired().IsConcurrencyToken();
    }
}

internal sealed class FiscalYearConfiguration : IEntityTypeConfiguration<FiscalYear>
{
    public void Configure(EntityTypeBuilder<FiscalYear> builder)
    {
        builder.ToTable("fiscal_years", t =>
            t.HasCheckConstraint(
                "CK_fiscal_years_date_range",
                "\"EndDate\" >= \"StartDate\""));

        builder.HasKey(y => y.Id);

        builder.Property(y => y.Name).IsRequired().HasMaxLength(64);
        builder.HasIndex(y => y.Name).IsUnique();

        builder.Property(y => y.StartDate).IsRequired();
        builder.Property(y => y.EndDate).IsRequired();
        builder.HasIndex(y => new { y.StartDate, y.EndDate });

        builder.Property(y => y.Status).IsRequired();
        builder.Property(y => y.Version).IsRequired().IsConcurrencyToken();

        builder.HasMany(y => y.Periods)
            .WithOne()
            .HasForeignKey(p => p.FiscalYearId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(y => y.Periods).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class FiscalPeriodConfiguration : IEntityTypeConfiguration<FiscalPeriod>
{
    public void Configure(EntityTypeBuilder<FiscalPeriod> builder)
    {
        builder.ToTable("fiscal_periods", t =>
        {
            t.HasCheckConstraint(
                "CK_fiscal_periods_number_range",
                "\"PeriodNumber\" >= 1 AND \"PeriodNumber\" <= 13");
            t.HasCheckConstraint(
                "CK_fiscal_periods_date_range",
                "\"EndDate\" >= \"StartDate\"");
        });

        builder.HasKey(p => p.Id);

        builder.Property(p => p.FiscalYearId).IsRequired();
        builder.Property(p => p.PeriodNumber).IsRequired();
        builder.Property(p => p.Name).IsRequired().HasMaxLength(64);
        builder.Property(p => p.StartDate).IsRequired();
        builder.Property(p => p.EndDate).IsRequired();
        builder.Property(p => p.IsAdjustmentPeriod).IsRequired();
        builder.Property(p => p.Status).IsRequired();
        builder.Property(p => p.Version).IsRequired().IsConcurrencyToken();

        builder.HasIndex(p => new { p.FiscalYearId, p.PeriodNumber }).IsUnique();
        builder.HasIndex(p => new { p.StartDate, p.EndDate });
    }
}

internal sealed class NumberSequenceConfiguration : IEntityTypeConfiguration<NumberSequence>
{
    public void Configure(EntityTypeBuilder<NumberSequence> builder)
    {
        builder.ToTable("number_sequences", t =>
        {
            t.HasCheckConstraint(
                "CK_number_sequences_next_number_positive",
                "\"NextNumber\" >= 1");
            t.HasCheckConstraint(
                "CK_number_sequences_padding_range",
                "\"PaddingLength\" >= 1 AND \"PaddingLength\" <= 12");
        });

        builder.HasKey(s => s.Id);

        builder.Property(s => s.DocumentType).IsRequired().HasMaxLength(50);
        builder.HasIndex(s => s.DocumentType).IsUnique();

        builder.Property(s => s.Prefix).IsRequired().HasMaxLength(20);
        builder.Property(s => s.NextNumber).IsRequired();
        builder.Property(s => s.PaddingLength).IsRequired();
        builder.Property(s => s.ResetPolicy).IsRequired();
        builder.Property(s => s.LastResetYear);
    }
}
