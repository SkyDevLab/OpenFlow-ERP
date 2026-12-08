using Microsoft.Extensions.Configuration;
using OpenFlowErp.Core.Persistence;

namespace OpenFlowErp.Infrastructure.Persistence;

/// <summary>
/// Configuration options for the application database provider and connection.
/// </summary>
/// <remarks>
/// There is intentionally no default connection string. Development defaults live in
/// <c>appsettings.Development.json</c>; every other environment must supply
/// <c>Database__ConnectionString</c> via environment variables or secrets.
/// </remarks>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    public DatabaseProvider Provider { get; set; } = DatabaseProvider.PostgreSQL;

    public string ConnectionString { get; set; } = string.Empty;

    public bool AutoMigrateOnStartup { get; set; }

    /// <summary>
    /// Binds and validates database options, failing fast with an actionable message when configuration is missing.
    /// </summary>
    /// <exception cref="InvalidOperationException">Required configuration is missing or invalid.</exception>
    public static DatabaseOptions FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var options = configuration.GetSection(SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        options.Validate();
        return options;
    }

    /// <exception cref="InvalidOperationException">Required configuration is missing or invalid.</exception>
    public void Validate()
    {
        if (!Enum.IsDefined(Provider))
        {
            throw new InvalidOperationException(
                $"Configuration '{SectionName}:{nameof(Provider)}' has unsupported value '{Provider}'. " +
                $"Supported values: {string.Join(", ", Enum.GetNames<DatabaseProvider>())}.");
        }

        if (string.IsNullOrWhiteSpace(ConnectionString))
        {
            throw new InvalidOperationException(
                $"Configuration '{SectionName}:{nameof(ConnectionString)}' must not be empty. " +
                "Provide it via the 'Database__ConnectionString' environment variable or a secret store " +
                "(for example a key-per-file secret named 'Database__ConnectionString').");
        }
    }

    public void ValidateForEnvironment(bool isDevelopment)
    {
        Validate();

        if (!isDevelopment && Provider == DatabaseProvider.Sqlite)
        {
            throw new InvalidOperationException(
                $"Configuration '{SectionName}:{nameof(Provider)}' cannot be 'Sqlite' in non-development environments. " +
                "SQLite is a test-only provider; PostgreSQL is required for production.");
        }
    }
}
