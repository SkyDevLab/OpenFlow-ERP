using Npgsql;

namespace OpenFlowErp.Tests.Integration.Postgres;

/// <summary>
/// Creates a uniquely named, empty PostgreSQL database for a test class and drops it afterwards.
/// </summary>
public sealed class PostgresDatabaseFixture : IAsyncLifetime
{
    private string? _adminConnectionString;

    public string ConnectionString { get; private set; } = string.Empty;

    public string DatabaseName { get; } = $"openerp_test_{Guid.NewGuid():N}";

    public async Task InitializeAsync()
    {
        if (!PostgresFactAttribute.IsConfigured)
        {
            if (PostgresFactAttribute.IsRequired)
            {
                throw new InvalidOperationException(
                    $"{PostgresFactAttribute.RequireVariable}=true but {PostgresFactAttribute.ConnectionVariable} is not set.");
            }

            return; // Tests are skipped by PostgresFactAttribute.
        }

        _adminConnectionString = Environment.GetEnvironmentVariable(PostgresFactAttribute.ConnectionVariable);
        await ExecuteAdminAsync($"CREATE DATABASE \"{DatabaseName}\"");

        ConnectionString = new NpgsqlConnectionStringBuilder(_adminConnectionString)
        {
            Database = DatabaseName,
            Pooling = false
        }.ConnectionString;
    }

    public async Task DisposeAsync()
    {
        if (_adminConnectionString is not null)
        {
            await ExecuteAdminAsync($"DROP DATABASE IF EXISTS \"{DatabaseName}\" WITH (FORCE)");
        }
    }

    private async Task ExecuteAdminAsync(string sql)
    {
        await using var admin = new NpgsqlConnection(_adminConnectionString);
        await admin.OpenAsync();
        await using var command = new NpgsqlCommand(sql, admin);
        await command.ExecuteNonQueryAsync();
    }
}
