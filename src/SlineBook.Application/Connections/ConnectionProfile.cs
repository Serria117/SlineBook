namespace SlineBook.Application.Connections;

/// <summary>
/// The three ways of reaching PostgreSQL shown in the UI (brief §4.3). Technically all are Npgsql;
/// the kind only changes the defaults.
/// </summary>
public enum ConnectionKind
{
    /// <summary>"Máy này" – PostgreSQL on this computer.</summary>
    Local = 0,

    /// <summary>"Máy chủ" – a server on the LAN (host name, domain or IP).</summary>
    Server = 1,

    /// <summary>"Qua VPN" – a server reached through Tailscale/WireGuard; longer timeouts.</summary>
    Vpn = 2,
}

/// <summary>SSL setting offered in the UI: Prefer by default, Require when "Bắt buộc SSL" is ticked.</summary>
public enum SslRequirement
{
    Prefer = 0,
    Require = 1,
}

/// <summary>
/// A saved connection profile. The password is not part of this record: it is stored separately,
/// encrypted with DPAPI, and only read when a connection string is built.
/// </summary>
public sealed record ConnectionProfile
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    public string Name { get; init; } = string.Empty;

    public ConnectionKind Kind { get; init; }

    public string Host { get; init; } = ConnectionDefaults.LocalHost;

    public int Port { get; init; } = ConnectionDefaults.Port;

    public string Username { get; init; } = string.Empty;

    public SslRequirement Ssl { get; init; } = SslRequirement.Prefer;

    /// <summary>Connect timeout in seconds; null = default for <see cref="Kind"/>.</summary>
    public int? TimeoutSeconds { get; init; }

    public int EffectiveTimeoutSeconds => TimeoutSeconds ?? ConnectionDefaults.TimeoutFor(Kind);

    public int EffectiveCommandTimeoutSeconds => ConnectionDefaults.CommandTimeoutFor(Kind);
}

/// <summary>Defaults per connection kind.</summary>
public static class ConnectionDefaults
{
    public const string LocalHost = "localhost";
    public const int Port = 5432;

    public static int TimeoutFor(ConnectionKind kind) => kind == ConnectionKind.Vpn ? 30 : 15;

    public static int CommandTimeoutFor(ConnectionKind kind) => kind == ConnectionKind.Vpn ? 120 : 60;

    public static ConnectionProfile NewProfile(ConnectionKind kind) => new()
    {
        Kind = kind,
        Name = kind switch
        {
            ConnectionKind.Local => "Máy này",
            ConnectionKind.Server => "Máy chủ",
            _ => "Qua VPN",
        },
        Host = kind == ConnectionKind.Local ? LocalHost : string.Empty,
        Port = Port,
    };
}
