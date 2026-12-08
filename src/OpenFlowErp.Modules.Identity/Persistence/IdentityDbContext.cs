using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Infrastructure.Persistence;
using OpenFlowErp.Modules.Identity.Domain;

namespace OpenFlowErp.Modules.Identity.Persistence;

/// <summary>
/// Identity module-owned DbContext. Internal so other modules cannot reach Identity tables directly.
/// Tables: PostgreSQL schema <c>identity</c>; SQLite prefix <c>identity_</c>.
/// </summary>
internal abstract class IdentityDbContext : ModuleDbContext
{
    public const string SchemaName = "identity";

    protected IdentityDbContext(DbContextOptions options)
        : base(options)
    {
    }

    public override string Schema => SchemaName;

    public DbSet<UserAccount> Users => Set<UserAccount>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();

    public DbSet<SecurityAuditLog> SecurityAuditLogs => Set<SecurityAuditLog>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(IdentityDbContext).Assembly,
            type => type.Namespace == typeof(IdentityDbContext).Namespace);
    }
}

/// <summary>
/// SQLite Identity context; owns migrations in <c>Persistence/Migrations/Sqlite</c>.
/// </summary>
internal sealed class SqliteIdentityDbContext : IdentityDbContext
{
    public SqliteIdentityDbContext(DbContextOptions<SqliteIdentityDbContext> options)
        : base(options)
    {
    }
}

/// <summary>
/// PostgreSQL Identity context; owns migrations in <c>Persistence/Migrations/Postgres</c>.
/// </summary>
internal sealed class PostgresIdentityDbContext : IdentityDbContext
{
    public PostgresIdentityDbContext(DbContextOptions<PostgresIdentityDbContext> options)
        : base(options)
    {
    }
}
