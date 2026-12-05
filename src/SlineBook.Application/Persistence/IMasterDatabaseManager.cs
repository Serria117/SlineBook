namespace SlineBook.Application.Persistence;

public sealed record MasterDatabaseStatus(bool Exists, IReadOnlyList<string> PendingMigrations, bool HasAdministrator);

/// <summary>Creates and upgrades <c>sline_master</c> on the configured server.</summary>
public interface IMasterDatabaseManager
{
    Task<MasterDatabaseStatus> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>Creates the database when missing, applies migrations and seeds built-in data. Idempotent.</summary>
    Task InitializeAsync(CancellationToken cancellationToken = default);
}
