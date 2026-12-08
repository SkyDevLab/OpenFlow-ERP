using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenFlowErp.Modules.Identity.Domain;

namespace OpenFlowErp.Modules.Identity.Persistence;

/// <summary>
/// Provider-neutral EF Core configuration for <see cref="UserAccount"/>.
/// </summary>
internal sealed class UserAccountConfiguration : IEntityTypeConfiguration<UserAccount>
{
    public void Configure(EntityTypeBuilder<UserAccount> builder)
    {
        // Module naming is applied by ModuleDbContext: PostgreSQL "identity"."users", SQLite "identity_users".
        builder.ToTable("users");

        builder.HasKey(u => u.Id);

        builder.Property(u => u.Email)
            .IsRequired()
            .HasMaxLength(320);

        builder.Property(u => u.NormalizedEmail)
            .IsRequired()
            .HasMaxLength(320);

        builder.HasIndex(u => u.NormalizedEmail)
            .IsUnique();

        builder.Property(u => u.DisplayName)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(u => u.PasswordHash)
            .HasMaxLength(512);

        builder.Property(u => u.SecurityStamp)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(u => u.IsActive)
            .IsRequired();

        builder.Property(u => u.AccessFailedCount)
            .IsRequired();
    }
}
