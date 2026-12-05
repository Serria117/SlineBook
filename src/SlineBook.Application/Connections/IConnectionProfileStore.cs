namespace SlineBook.Application.Connections;

/// <summary>
/// Persists connection profiles (in <c>%APPDATA%\SlineBook\connections.json</c>). Passwords are encrypted
/// with DPAPI (current Windows user) and never written to logs.
/// </summary>
public interface IConnectionProfileStore
{
    Task<IReadOnlyList<ConnectionProfile>> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>Saves (insert or update) a profile. <paramref name="password"/> null keeps the stored password.</summary>
    Task SaveAsync(ConnectionProfile profile, string? password, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid profileId, CancellationToken cancellationToken = default);

    /// <summary>Decrypted password of a profile, or null when none is stored.</summary>
    Task<string?> GetPasswordAsync(Guid profileId, CancellationToken cancellationToken = default);

    Task<Guid?> GetLastUsedAsync(CancellationToken cancellationToken = default);

    Task SetLastUsedAsync(Guid profileId, CancellationToken cancellationToken = default);
}
