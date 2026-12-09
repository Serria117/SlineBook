namespace SlineBook.Application.Auth;

/// <summary>Saved sign-in credentials loaded from the local DPAPI-protected store.</summary>
public sealed record SavedLoginCredentials(string UserName, string Password);

/// <summary>
/// Persists the remembered application login credentials in <c>%APPDATA%\SlineBook\saved-login.json</c>.
/// The password is encrypted with DPAPI (current Windows user) and never written in plaintext.
/// </summary>
public interface ILoginCredentialStore
{
    Task<SavedLoginCredentials?> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(string userName, string password, CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}
