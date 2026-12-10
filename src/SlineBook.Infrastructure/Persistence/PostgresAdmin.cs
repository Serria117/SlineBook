using Npgsql;

namespace SlineBook.Infrastructure.Persistence;

/// <summary>Server-level SQL (create/drop/list databases) run on the maintenance database.</summary>
internal static class PostgresAdmin
{
    public static async Task<bool> DatabaseExistsAsync(string maintenanceConnectionString, string name, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(maintenanceConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand("select exists(select 1 from pg_database where datname = @name)", connection);
        cmd.Parameters.AddWithValue("name", name);
        return await cmd.ExecuteScalarAsync(cancellationToken) is true;
    }

    public static async Task<IReadOnlySet<string>> ListDatabasesAsync(string maintenanceConnectionString, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(maintenanceConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand("select datname from pg_database", connection);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        var names = new HashSet<string>(StringComparer.Ordinal);
        while (await reader.ReadAsync(cancellationToken))
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    public static async Task<bool> CanCreateDatabasesAsync(string maintenanceConnectionString, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(maintenanceConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand("select rolcreatedb or rolsuper from pg_roles where rolname = current_user", connection);
        return await cmd.ExecuteScalarAsync(cancellationToken) is true;
    }

    /// <summary>
    /// CREATE DATABASE cannot take parameters, so <paramref name="name"/> must already be validated
    /// (only <c>[a-z0-9_]</c>, see <c>DatabaseNaming</c>); it is quoted as well.
    /// </summary>
    public static async Task CreateDatabaseAsync(string maintenanceConnectionString, string name, CancellationToken cancellationToken)
    {
        EnsureSafeIdentifier(name);
        await using var connection = new NpgsqlConnection(maintenanceConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand($"CREATE DATABASE \"{name}\" WITH ENCODING 'UTF8' TEMPLATE template0", connection);
        try
        {
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            throw new Application.Persistence.MissingCreateDbPermissionException(ex.MessageText, ex);
        }
    }

    public static async Task DropDatabaseAsync(string maintenanceConnectionString, string name, CancellationToken cancellationToken)
    {
        EnsureSafeIdentifier(name);
        NpgsqlConnection.ClearAllPools();
        await using var connection = new NpgsqlConnection(maintenanceConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", connection);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task ReplaceDatabaseAsync(string maintenanceConnectionString, string stagingName, string targetName, CancellationToken cancellationToken)
    {
        EnsureSafeIdentifier(stagingName);
        EnsureSafeIdentifier(targetName);
        NpgsqlConnection.ClearAllPools();
        await using var connection = new NpgsqlConnection(maintenanceConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using (var dropCmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{targetName}\" WITH (FORCE)", connection))
        {
            await dropCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var renameCmd = new NpgsqlCommand($"ALTER DATABASE \"{stagingName}\" RENAME TO \"{targetName}\"", connection))
        {
            await renameCmd.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static void EnsureSafeIdentifier(string name)
    {
        if (name.Length is 0 or > 63 || !name.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_'))
        {
            throw new ArgumentException($"Unsafe database name: '{name}'.", nameof(name));
        }
    }
}
