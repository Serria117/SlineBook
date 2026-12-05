namespace SlineBook.Infrastructure.Tests;

/// <summary>
/// Integration tests need a real PostgreSQL server. Set the environment variable
/// <c>SLINEBOOK_TEST_PG</c> to an Npgsql connection string for a role with CREATEDB
/// (e.g. <c>Host=localhost;Username=sline_test;Password=...</c>). Without it, the tests are skipped.
/// </summary>
internal static class TestDatabase
{
    public const string EnvironmentVariable = "SLINEBOOK_TEST_PG";

    public static string RequireConnectionString()
    {
        var value = Environment.GetEnvironmentVariable(EnvironmentVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(value), $"{EnvironmentVariable} is not set; skipping PostgreSQL integration test.");
        return value!;
    }
}
