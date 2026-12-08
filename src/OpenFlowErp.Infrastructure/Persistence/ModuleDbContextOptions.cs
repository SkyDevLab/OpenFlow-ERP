using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;

namespace OpenFlowErp.Infrastructure.Persistence;

/// <summary>
/// Applies provider configuration and per-module migration history isolation to module DbContext options.
/// Shared by runtime registration and design-time factories so both produce identical options.
/// </summary>
public static class ModuleDbContextOptions
{
    public const string MigrationsHistoryTableName = "__EFMigrationsHistory";

    /// <summary>
    /// Gets the migrations history table for a module.
    /// PostgreSQL: <c>{schema}.__EFMigrationsHistory</c>. SQLite: <c>__EFMigrationsHistory_{schema}</c>.
    /// </summary>
    public static (string Table, string? Schema) GetMigrationsHistoryTable(DatabaseProvider provider, string schema) =>
        provider == DatabaseProvider.PostgreSQL
            ? (MigrationsHistoryTableName, schema)
            : ($"{MigrationsHistoryTableName}_{schema}", null);

    public static DbContextOptionsBuilder Configure(
        DbContextOptionsBuilder builder,
        DatabaseProvider provider,
        string connectionString,
        string schema)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);

        var (historyTable, historySchema) = GetMigrationsHistoryTable(provider, schema);

        return provider switch
        {
            DatabaseProvider.Sqlite => builder.UseSqlite(
                connectionString,
                sqlite => sqlite.MigrationsHistoryTable(historyTable, historySchema)),
            DatabaseProvider.PostgreSQL => builder.UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsHistoryTable(historyTable, historySchema)),
            _ => throw new InvalidOperationException($"Unsupported database provider: '{provider}'.")
        };
    }

    public static DbContextOptionsBuilder Configure(
        DbContextOptionsBuilder builder,
        DatabaseProvider provider,
        DbConnection connection,
        string schema)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);

        var (historyTable, historySchema) = GetMigrationsHistoryTable(provider, schema);

        return provider switch
        {
            DatabaseProvider.PostgreSQL => builder.UseNpgsql(
                connection,
                npgsql => npgsql.MigrationsHistoryTable(historyTable, historySchema)),
            _ => throw new InvalidOperationException(
                $"Shared DbConnection configuration is only supported for PostgreSQL, not '{provider}'.")
        };
    }
}
