using System.Security.Cryptography;
using System.Text.Json;
using SlineBook.Application.Portal;
using SlineBook.Infrastructure.Connections;

namespace SlineBook.Infrastructure.Portal;

/// <summary>
/// Keeps the e-invoice portal account of each company in <c>%APPDATA%\SlineBook\portal-credentials.json</c>, with the
/// password as DPAPI ciphertext only. It sits outside the dataset database on purpose: a backup or a restore must
/// never carry a portal password to another machine, and the master database is shared by every company on the PC.
/// The same Windows user is the only one who can read the ciphertext (ADR-062).
/// </summary>
public sealed class PortalCredentialStore : IPortalCredentialStore, IDisposable
{
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SlineBook", "portal-credentials.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly ISecretProtector _protector;
    private readonly string _filePath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public PortalCredentialStore(ISecretProtector protector, string? filePath = null)
    {
        _protector = protector ?? throw new ArgumentNullException(nameof(protector));
        _filePath = filePath ?? DefaultPath;
    }

    public async Task<PortalCredential?> FindAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        var file = await ReadAsync(cancellationToken);
        if (file.Companies.FirstOrDefault(c => c.CompanyId == companyId) is not { } stored)
        {
            return null;
        }

        return new PortalCredential(stored.Username, Unprotect(stored.ProtectedPassword));
    }

    public async Task SaveAsync(Guid companyId, PortalCredential credential, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credential);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var file = await ReadAsync(cancellationToken);
            var existing = file.Companies.FirstOrDefault(c => c.CompanyId == companyId);

            // An empty password on the form means "keep the one already stored".
            var protectedPassword = credential.Password is null
                ? existing?.ProtectedPassword
                : _protector.Protect(credential.Password);

            file.Companies.RemoveAll(c => c.CompanyId == companyId);
            file.Companies.Add(new StoredCredential(companyId, credential.Username.Trim(), protectedPassword, DateTimeOffset.UtcNow));
            await WriteAsync(file, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RemoveAsync(Guid companyId, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var file = await ReadAsync(cancellationToken);
            if (file.Companies.RemoveAll(c => c.CompanyId == companyId) > 0)
            {
                await WriteAsync(file, cancellationToken);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private string? Unprotect(string? protectedPassword)
    {
        if (string.IsNullOrEmpty(protectedPassword))
        {
            return null;
        }

        try
        {
            return _protector.Unprotect(protectedPassword);
        }
        catch (CryptographicException)
        {
            // Written by another Windows user on this machine: the password must be typed again.
            return null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private async Task<CredentialFile> ReadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
        {
            return new CredentialFile();
        }

        try
        {
            await using var stream = File.OpenRead(_filePath);
            return await JsonSerializer.DeserializeAsync<CredentialFile>(stream, JsonOptions, cancellationToken)
                ?? new CredentialFile();
        }
        catch (JsonException)
        {
            // A damaged file must not stop a fetch; the accounts are asked for again.
            return new CredentialFile();
        }
    }

    private async Task WriteAsync(CredentialFile file, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        await using var stream = File.Create(_filePath);
        await JsonSerializer.SerializeAsync(stream, file, JsonOptions, cancellationToken);
    }

    private sealed record StoredCredential(Guid CompanyId, string Username, string? ProtectedPassword, DateTimeOffset UpdatedAt);

    private sealed class CredentialFile
    {
        public int Version { get; set; } = 1;

        public List<StoredCredential> Companies { get; set; } = [];
    }
}
