using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Domain;
using OpenFlowErp.Core.Persistence;

namespace OpenFlowErp.Infrastructure.Persistence;

/// <summary>
/// Provider-aware base class for module-owned DbContexts.
/// </summary>
/// <remarks>
/// <para>
/// Each module derives one abstract context (entity sets and configuration) plus one thin sealed context per
/// provider (SQLite and PostgreSQL) so EF Core keeps a separate model cache, migration set, and model snapshot
/// per provider.
/// </para>
/// <para>
/// This base applies the cross-cutting conventions only:
/// PostgreSQL maps every table into the module schema; SQLite (no schema support) prefixes every table with
/// <c>{schema}_</c>; SQLite stores <see cref="DateTimeOffset"/> as UTC ticks so comparisons and ordering translate.
/// It also rejects entity types owned by other modules.
/// </para>
/// </remarks>
public abstract class ModuleDbContext : DbContext
{
    protected ModuleDbContext(DbContextOptions options)
        : base(options)
    {
    }

    /// <summary>
    /// Gets the module schema (PostgreSQL) or table prefix (SQLite). Must match the value passed to
    /// <see cref="ModuleDbContextOptions.Configure"/> so the migration history table lives with the module tables.
    /// </summary>
    public abstract string Schema { get; }

    /// <summary>
    /// Gets the database provider this context instance is configured for.
    /// </summary>
    public DatabaseProvider Provider => Database.IsNpgsql()
        ? DatabaseProvider.PostgreSQL
        : Database.IsSqlite()
            ? DatabaseProvider.Sqlite
            : throw new NotSupportedException($"Database provider '{Database.ProviderName}' is not supported.");

    /// <summary>
    /// Configures the module's entity types (typically via <c>ApplyConfigurationsFromAssembly</c>).
    /// Use unprefixed, schema-less table names; the base class applies module naming per provider.
    /// </summary>
    protected abstract void ConfigureModel(ModelBuilder modelBuilder);

    protected sealed override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        ConfigureModel(modelBuilder);
        EnsureModuleOwnership(modelBuilder);

        if (Provider == DatabaseProvider.PostgreSQL)
        {
            modelBuilder.HasDefaultSchema(Schema);
        }
        else
        {
            ApplySqliteTablePrefix(modelBuilder, Schema + "_");
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);

        if (Provider == DatabaseProvider.Sqlite)
        {
            // Also applies to DateTimeOffset? properties.
            configurationBuilder.Properties<DateTimeOffset>()
                .HaveConversion<UtcTicksDateTimeOffsetConverter>();
        }
    }

    private void EnsureModuleOwnership(ModelBuilder modelBuilder)
    {
        var moduleAssembly = GetType().Assembly;
        var sharedKernelAssembly = typeof(EntityBase).Assembly;

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            var assembly = entityType.ClrType.Assembly;
            if (!entityType.HasSharedClrType && assembly != moduleAssembly && assembly != sharedKernelAssembly)
            {
                throw new InvalidOperationException(
                    $"Entity type '{entityType.ClrType.FullName}' is not owned by module context '{GetType().Name}'. " +
                    "Modules must not map entities from other modules; use explicit contracts instead.");
            }
        }
    }

    private static void ApplySqliteTablePrefix(ModelBuilder modelBuilder, string prefix)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes().ToList())
        {
            if (entityType.BaseType is not null)
            {
                continue;
            }

            var tableName = entityType.GetTableName();
            if (tableName is null)
            {
                continue;
            }

            // Owned types sharing the owner's table follow the owner's (prefixed) table name automatically.
            var ownership = entityType.FindOwnership();
            if (ownership is not null && tableName == ownership.PrincipalEntityType.GetTableName())
            {
                continue;
            }

            entityType.SetSchema(null);
            if (!tableName.StartsWith(prefix, StringComparison.Ordinal))
            {
                entityType.SetTableName(prefix + tableName);
            }
        }
    }
}
