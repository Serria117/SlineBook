namespace SlineBook.Application.Connections;

public sealed record ConnectionTestResult(
    bool Success,
    string? ServerVersion,
    TimeSpan? Latency,
    bool MasterExists,
    string? MasterSchemaVersion,
    bool CanCreateDatabases,
    string? ErrorMessage);

/// <summary>"Kiểm tra kết nối": PostgreSQL version, latency and master schema version.</summary>
public interface IConnectionTester
{
    Task<ConnectionTestResult> TestAsync(ConnectionProfile profile, string password, CancellationToken cancellationToken = default);
}
