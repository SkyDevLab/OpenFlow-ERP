namespace OpenFlowErp.Tests.Integration.Postgres;

/// <summary>
/// Marks a test that requires a real PostgreSQL server configured through <c>OPENERP_TEST_POSTGRES_CONNECTION</c>
/// (a connection string allowed to create and drop databases). When it is missing the test is reported as
/// <b>skipped</b>, never as passed. With <c>OPENERP_REQUIRE_POSTGRES_TESTS=true</c> (set in CI) the test is never
/// skipped, so a missing or unreachable database fails it.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class PostgresFactAttribute : FactAttribute
{
    public const string ConnectionVariable = "OPENERP_TEST_POSTGRES_CONNECTION";
    public const string RequireVariable = "OPENERP_REQUIRE_POSTGRES_TESTS";

    public PostgresFactAttribute()
    {
        if (!IsConfigured && !IsRequired)
        {
            Skip = $"PostgreSQL is not configured. Set {ConnectionVariable} (and {RequireVariable}=true to make these tests mandatory).";
        }
    }

    public static bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable));

    public static bool IsRequired =>
        string.Equals(Environment.GetEnvironmentVariable(RequireVariable), "true", StringComparison.OrdinalIgnoreCase);
}
