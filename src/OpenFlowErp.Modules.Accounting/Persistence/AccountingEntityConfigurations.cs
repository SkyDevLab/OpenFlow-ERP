using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenFlowErp.Modules.Accounting.Domain;

namespace OpenFlowErp.Modules.Accounting.Persistence;

internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable("accounts");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Code).HasMaxLength(30).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(1000);
        builder.Property(x => x.Type).HasConversion<int>().IsRequired();
        builder.Property(x => x.ControlAccountType).HasConversion<int?>();
        builder.Ignore(x => x.NormalBalance);

        builder.HasIndex(x => x.Code).IsUnique();
        builder.HasIndex(x => x.ParentAccountId);
        builder.HasIndex(x => x.Type);
    }
}

internal sealed class JournalEntryConfiguration : IEntityTypeConfiguration<JournalEntry>
{
    public void Configure(EntityTypeBuilder<JournalEntry> builder)
    {
        builder.ToTable("journal_entries");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.JournalNumber).HasMaxLength(50).IsRequired();
        builder.Property(x => x.CurrencyCode).HasMaxLength(10).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(500).IsRequired();
        builder.Property(x => x.ReferenceNumber).HasMaxLength(100);
        builder.Property(x => x.Status).HasConversion<int>().IsRequired();
        builder.Property(x => x.SourceModule).HasMaxLength(50).IsRequired();
        builder.Property(x => x.SourceDocumentType).HasMaxLength(50);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(200);
        builder.Property(x => x.ReversalReason).HasMaxLength(500);
        builder.Property(x => x.TotalDebit).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.TotalCredit).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.Ignore(x => x.IsBalanced);

        builder.HasIndex(x => x.JournalNumber).IsUnique();
        builder.HasIndex(x => x.IdempotencyKey).IsUnique().HasFilter("\"IdempotencyKey\" IS NOT NULL");
        builder.HasIndex(x => x.ReversesJournalId).IsUnique().HasFilter("\"ReversesJournalId\" IS NOT NULL");
        builder.HasIndex(x => new { x.Status, x.EntryDate });
        builder.HasIndex(x => x.EntryDate);
        builder.HasIndex(x => new { x.SourceModule, x.SourceDocumentId });

        builder.HasMany(x => x.Lines)
            .WithOne()
            .HasForeignKey(x => x.JournalEntryId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class JournalEntryLineConfiguration : IEntityTypeConfiguration<JournalEntryLine>
{
    public void Configure(EntityTypeBuilder<JournalEntryLine> builder)
    {
        builder.ToTable("journal_entry_lines", t =>
        {
            t.HasCheckConstraint("ck_journal_entry_lines_amounts",
                "\"Debit\" >= 0 AND \"Credit\" >= 0 AND ((\"Debit\" > 0 AND \"Credit\" = 0) OR (\"Debit\" = 0 AND \"Credit\" > 0))");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.Debit).HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.Credit).HasPrecision(18, 4).IsRequired();

        builder.HasIndex(x => new { x.JournalEntryId, x.LineNumber }).IsUnique();
        builder.HasIndex(x => x.AccountId);
    }
}
