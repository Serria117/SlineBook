using System.Security.Cryptography;
using System.Text.Json;
using SlineBook.Application.SlineStore;
using SlineBook.Infrastructure.Connections;

namespace SlineBook.Infrastructure.SlineStore;

/// <summary>
/// Keeps the SLINE connection of this Windows user in <c>%APPDATA%\SlineBook\sline-connection.json</c>, the API key as
/// DPAPI ciphertext only. Like the portal passwords it stays out of the databases, so no backup carries it (ADR-076).
/// </summary>
public sealed class SlineConnectionStore : ISlineConnectionStore, IDisposable
{
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SlineBook", "sline-connection.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly ISecretProtector _protector;
    private readonly string _filePath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public SlineConnectionStore(ISecretProtector protector, string? filePath = null)
    {
        _protector = protector ?? throw new ArgumentNullException(nameof(protector));
        _filePath = filePath ?? DefaultPath;
    }

    public async Task<SlineConnection?> FindAsync(CancellationToken cancellationToken = default) =>
        // An address edited by hand to something not allowed must never receive the key.
        await ReadAsync(cancellationToken) is { } stored && SlineConnectionRules.TryNormalizeUrl(stored.ServerUrl, out var url)
            ? new SlineConnection(url, Unprotect(stored.ProtectedApiKey))
            : null;

    public async Task SaveAsync(SlineConnection connection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (!SlineConnectionRules.TryNormalizeUrl(connection.ServerUrl, out var url))
        {
            throw new ArgumentException("The server address is not allowed.", nameof(connection));
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var existing = await ReadAsync(cancellationToken);

            // "Keep the stored key" never carries it over to another server.
            var protectedKey = connection.ApiKey is { } key
                ? _protector.Protect(key)
                : existing is not null && SlineConnectionRules.SameServer(existing.ServerUrl, url)
                    ? existing.ProtectedApiKey
                    : null;

            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            await using var stream = File.Create(_filePath);
            await JsonSerializer.SerializeAsync(stream, new StoredConnection(url, protectedKey), JsonOptions, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RemoveAsync(CancellationToken cancellationToken = default)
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

    public void Dispose() => _gate.Dispose();

    private string? Unprotect(string? protectedKey)
    {
        if (string.IsNullOrEmpty(protectedKey))
        {
            return null;
        }

        try
        {
            return _protector.Unprotect(protectedKey);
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

    private async Task<StoredConnection?> ReadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
        {
            return null;
        }

        try
        {
            await using var stream = File.OpenRead(_filePath);
            return await JsonSerializer.DeserializeAsync<StoredConnection>(stream, JsonOptions, cancellationToken);
        }
        catch (JsonException)
        {
            // A damaged file is as good as none: the connection is asked for again.
            return null;
        }
    }

    private sealed record StoredConnection(string ServerUrl, string? ProtectedApiKey);
}
