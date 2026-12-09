using System.Security.Cryptography;
using System.Text.Json;
using SlineBook.Application.Auth;
using SlineBook.Infrastructure.Connections;

namespace SlineBook.Infrastructure.Auth;

/// <summary>
/// JSON file store for remembered application login credentials, default <c>%APPDATA%\SlineBook\saved-login.json</c>.
/// Passwords are stored only as DPAPI ciphertext (base64).
/// </summary>
public sealed class LoginCredentialStore(ISecretProtector protector, string? filePath = null) : ILoginCredentialStore, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    private readonly string _filePath = filePath ?? DefaultPath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SlineBook", "saved-login.json");

    public void Dispose() => _gate.Dispose();

    public async Task<SavedLoginCredentials?> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(_filePath))
            {
                return null;
            }

            StoredLogin? stored;
            try
            {
                await using var stream = File.OpenRead(_filePath);
                stored = await JsonSerializer.DeserializeAsync<StoredLogin>(stream, JsonOptions, cancellationToken);
            }
            catch (JsonException)
            {
                return null;
            }

            if (stored is null || string.IsNullOrWhiteSpace(stored.UserName) || string.IsNullOrEmpty(stored.ProtectedPassword))
            {
                return null;
            }

            try
            {
                var password = protector.Unprotect(stored.ProtectedPassword);
                return new SavedLoginCredentials(stored.UserName, password);
            }
            catch (CryptographicException)
            {
                return null;
            }
            catch (FormatException)
            {
                return null;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(string userName, string password, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userName);
        ArgumentNullException.ThrowIfNull(password);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            var stored = new StoredLogin(userName.Trim(), protector.Protect(password));
            var temp = _filePath + ".tmp";
            await using (var stream = File.Create(temp))
            {
                await JsonSerializer.SerializeAsync(stream, stored, JsonOptions, cancellationToken);
            }

            File.Move(temp, _filePath, overwrite: true);
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ClearCoreAsync(cancellationToken);
    }

    private async Task ClearCoreAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (File.Exists(_filePath))
            {
                File.Delete(_filePath);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private sealed record StoredLogin(string UserName, string ProtectedPassword);
}
