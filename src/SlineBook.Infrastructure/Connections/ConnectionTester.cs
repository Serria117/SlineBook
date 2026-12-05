using System.Diagnostics;
using Npgsql;
using SlineBook.Application.Connections;
using SlineBook.Domain.Datasets;

namespace SlineBook.Infrastructure.Connections;

/// <summary>"Kiểm tra kết nối": server version, round-trip latency, CREATEDB right and master schema version.</summary>
public sealed class ConnectionTester : IConnectionTester
{
    public async Task<ConnectionTestResult> TestAsync(ConnectionProfile profile, string password, CancellationToken cancellationToken = default)
    {
        var connectionString = NpgsqlConnectionStrings.Build(profile, password, NpgsqlConnectionStrings.MaintenanceDatabase);
        try
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);

            var stopwatch = Stopwatch.StartNew();
            await using (var ping = new NpgsqlCommand("select 1", connection))
            {
                await ping.ExecuteScalarAsync(cancellationToken);
            }

            var latency = stopwatch.Elapsed;
            var version = $"PostgreSQL {connection.PostgreSqlVersion}";

            bool canCreate;
            await using (var cmd = new NpgsqlCommand("select rolcreatedb or rolsuper from pg_roles where rolname = current_user", connection))
            {
                canCreate = await cmd.ExecuteScalarAsync(cancellationToken) is true;
            }

            bool masterExists;
            await using (var cmd = new NpgsqlCommand("select exists(select 1 from pg_database where datname = @name)", connection))
            {
                cmd.Parameters.AddWithValue("name", DatabaseNaming.MasterDatabaseName);
                masterExists = await cmd.ExecuteScalarAsync(cancellationToken) is true;
            }

            string? masterVersion = null;
            if (masterExists)
            {
                masterVersion = await ReadMasterVersionAsync(NpgsqlConnectionStrings.WithDatabase(connectionString, DatabaseNaming.MasterDatabaseName), cancellationToken);
            }

            return new ConnectionTestResult(true, version, latency, masterExists, masterVersion, canCreate, null);
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException or InvalidOperationException)
        {
            return new ConnectionTestResult(false, null, null, false, null, false, ex.Message);
        }
    }

    private static async Task<string?> ReadMasterVersionAsync(string connectionString, CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var cmd = new NpgsqlCommand(
                "select app_version from schema_info order by id desc limit 1", connection);
            return await cmd.ExecuteScalarAsync(cancellationToken) as string;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            return null;
        }
    }
}
