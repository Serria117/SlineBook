using Npgsql;
using SlineBook.Application.Connections;

namespace SlineBook.Infrastructure.Connections;

/// <summary>Builds Npgsql connection strings from a <see cref="ConnectionProfile"/>. Results contain the password: never log them.</summary>
public static class NpgsqlConnectionStrings
{
    public const string MaintenanceDatabase = "postgres";
    public const string ApplicationName = "SlineBook";

    public static string Build(ConnectionProfile profile, string password, string database)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = profile.Host,
            Port = profile.Port,
            Username = profile.Username,
            Password = password,
            Database = database,
            SslMode = profile.Ssl == SslRequirement.Require ? SslMode.Require : SslMode.Prefer,
            Timeout = profile.EffectiveTimeoutSeconds,
            CommandTimeout = profile.EffectiveCommandTimeoutSeconds,
            ApplicationName = ApplicationName,
            IncludeErrorDetail = false,
        };
        return builder.ConnectionString;
    }

    /// <summary>Same server and credentials, another database.</summary>
    public static string WithDatabase(string connectionString, string database) =>
        new NpgsqlConnectionStringBuilder(connectionString) { Database = database }.ConnectionString;

    /// <summary>Safe for logs: password removed.</summary>
    public static string Redact(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString) { Password = null };
        return builder.ConnectionString;
    }
}
