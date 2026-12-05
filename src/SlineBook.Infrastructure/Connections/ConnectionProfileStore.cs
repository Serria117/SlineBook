using System.Text.Json;
using System.Text.Json.Serialization;
using SlineBook.Application.Connections;

namespace SlineBook.Infrastructure.Connections;

/// <summary>
/// JSON file store for connection profiles, default <c>%APPDATA%\SlineBook\connections.json</c>.
/// Passwords are stored only as DPAPI ciphertext (base64) next to the profile.
/// </summary>
public sealed class ConnectionProfileStore(ISecretProtector protector, string? filePath = null) : IConnectionProfileStore, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _filePath = filePath ?? DefaultPath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SlineBook", "connections.json");

    public void Dispose() => _gate.Dispose();

    public async Task<IReadOnlyList<ConnectionProfile>> LoadAsync(CancellationToken cancellationToken = default)
    {
        var file = await ReadAsync(cancellationToken);
        return file.Profiles.Select(p => p.Profile).ToList();
    }

    public async Task SaveAsync(ConnectionProfile profile, string? password, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var file = await ReadAsync(cancellationToken);
            var existing = file.Profiles.FirstOrDefault(p => p.Profile.Id == profile.Id);
            var protectedPassword = password is null ? existing?.ProtectedPassword : protector.Protect(password);
            file.Profiles.RemoveAll(p => p.Profile.Id == profile.Id);
            file.Profiles.Add(new StoredProfile(profile, protectedPassword));
            await WriteAsync(file, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task DeleteAsync(Guid profileId, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var file = await ReadAsync(cancellationToken);
            file.Profiles.RemoveAll(p => p.Profile.Id == profileId);
            if (file.LastUsed == profileId)
            {
                file.LastUsed = null;
            }

            await WriteAsync(file, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string?> GetPasswordAsync(Guid profileId, CancellationToken cancellationToken = default)
    {
        var file = await ReadAsync(cancellationToken);
        var stored = file.Profiles.FirstOrDefault(p => p.Profile.Id == profileId)?.ProtectedPassword;
        return stored is null ? null : protector.Unprotect(stored);
    }

    public async Task<Guid?> GetLastUsedAsync(CancellationToken cancellationToken = default) =>
        (await ReadAsync(cancellationToken)).LastUsed;

    public async Task SetLastUsedAsync(Guid profileId, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var file = await ReadAsync(cancellationToken);
            file.LastUsed = profileId;
            await WriteAsync(file, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<ProfileFile> ReadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
        {
            return new ProfileFile();
        }

        await using var stream = File.OpenRead(_filePath);
        return await JsonSerializer.DeserializeAsync<ProfileFile>(stream, JsonOptions, cancellationToken) ?? new ProfileFile();
    }

    private async Task WriteAsync(ProfileFile file, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        var temp = _filePath + ".tmp";
        await using (var stream = File.Create(temp))
        {
            await JsonSerializer.SerializeAsync(stream, file, JsonOptions, cancellationToken);
        }

        File.Move(temp, _filePath, overwrite: true);
    }

    private sealed class ProfileFile
    {
        public int Version { get; set; } = 1;

        public Guid? LastUsed { get; set; }

        public List<StoredProfile> Profiles { get; set; } = [];
    }

    private sealed record StoredProfile(ConnectionProfile Profile, string? ProtectedPassword);
}
