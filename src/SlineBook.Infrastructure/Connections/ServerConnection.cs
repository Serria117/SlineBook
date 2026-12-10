using SlineBook.Application.Connections;

namespace SlineBook.Infrastructure.Connections;

internal sealed record PgConnectionParams(string Host, int Port, string Username, string Password, string SslMode);

/// <summary>Holds the active server connection for this application session (singleton).</summary>
public sealed class ServerConnection : IServerConnection
{
    private string? _password;

    public ConnectionProfile? Profile { get; private set; }

    public bool IsConfigured => Profile is not null;

    /// <summary>Name of the master database. Always <c>sline_master</c> in the app; integration tests use a throw-away name.</summary>
    public string MasterDatabaseName { get; set; } = Domain.Datasets.DatabaseNaming.MasterDatabaseName;

    public void Configure(ConnectionProfile profile, string password)
    {
        Profile = profile ?? throw new ArgumentNullException(nameof(profile));
        _password = password ?? string.Empty;
    }

    /// <summary>Configures from a raw connection string (tests and tooling).</summary>
    public void Configure(string connectionString)
    {
        var builder = new Npgsql.NpgsqlConnectionStringBuilder(connectionString);
        Configure(
            new ConnectionProfile
            {
                Name = "direct",
                Kind = ConnectionKind.Server,
                Host = builder.Host ?? ConnectionDefaults.LocalHost,
                Port = builder.Port,
                Username = builder.Username ?? string.Empty,
                Ssl = builder.SslMode == Npgsql.SslMode.Require ? SslRequirement.Require : SslRequirement.Prefer,
            },
            builder.Password ?? string.Empty);
    }

    public string BuildConnectionString(string database)
    {
        if (Profile is null)
        {
            throw new InvalidOperationException("No server connection is configured.");
        }

        return NpgsqlConnectionStrings.Build(Profile, _password!, database);
    }

    internal PgConnectionParams GetConnectionParams()
    {
        if (Profile is null)
        {
            throw new InvalidOperationException("No server connection is configured.");
        }

        var sslMode = Profile.Ssl == SslRequirement.Require ? "require" : "prefer";
        return new PgConnectionParams(Profile.Host, Profile.Port, Profile.Username, _password ?? string.Empty, sslMode);
    }
}
