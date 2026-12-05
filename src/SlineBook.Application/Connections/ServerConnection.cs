namespace SlineBook.Application.Connections;

/// <summary>
/// The active connection of this application session: a profile plus the password typed or loaded for it.
/// Builds connection strings for the master database and for each dataset database.
/// </summary>
public interface IServerConnection
{
    ConnectionProfile? Profile { get; }

    bool IsConfigured { get; }

    void Configure(ConnectionProfile profile, string password);

    /// <summary>Connection string for <paramref name="database"/>. Never log the returned value.</summary>
    string BuildConnectionString(string database);
}
