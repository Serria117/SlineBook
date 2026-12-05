using Npgsql;

namespace SlineBook.Infrastructure.Tests;

/// <summary>
/// Integration tests need a real PostgreSQL server. Set the environment variable
/// <c>SLINEBOOK_TEST_PG</c> to an Npgsql connection string for a role with CREATEDB
/// (e.g. <c>Host=localhost;Username=sline_admin;Password=...</c>; see scripts/setup-dev-postgres.ps1).
/// Without it, the tests are skipped.
/// </summary>
internal static class TestDatabase
{
    public const string EnvironmentVariable = "SLINEBOOK_TEST_PG";

    /// <summary>
    /// Connection string to the server's maintenance database (<c>postgres</c> unless the
    /// variable names another one). Tests create and drop their own databases from here.
    /// </summary>
    public static string RequireServerConnectionString()
    {
        var value = Environment.GetEnvironmentVariable(EnvironmentVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(value), $"{EnvironmentVariable} is not set; skipping PostgreSQL integration test.");

        var builder = new NpgsqlConnectionStringBuilder(value);
        if (string.IsNullOrEmpty(builder.Database))
        {
            builder.Database = "postgres";
        }

        return builder.ConnectionString;
    }
}
