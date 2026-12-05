using Npgsql;

namespace SlineBook.Infrastructure.Tests;

public sealed class PostgresConnectivityTests
{
    [Fact]
    public async Task Can_connect_to_test_server()
    {
        var connectionString = TestDatabase.RequireServerConnectionString();

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand("select version()", connection);
        var version = (string?)await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);

        version.ShouldNotBeNull();
        version.ShouldStartWith("PostgreSQL");
    }
}
