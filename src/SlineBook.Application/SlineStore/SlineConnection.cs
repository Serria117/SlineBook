using SlineBook.Application.Common;

namespace SlineBook.Application.SlineStore;

/// <summary>Where the store is and the key to read it. The key is left out of <see cref="ToString"/> on purpose.</summary>
public sealed record SlineConnection(string ServerUrl, string? ApiKey)
{
    public override string ToString() => $"SlineConnection {{ ServerUrl = {ServerUrl} }}";
}

/// <summary>The one SLINE connection of the signed-in Windows user, kept outside the dataset (ADR-076).</summary>
public interface ISlineConnectionStore
{
    /// <summary>Null when nothing is stored; the key is null when it cannot be read.</summary>
    Task<SlineConnection?> FindAsync(CancellationToken cancellationToken = default);

    /// <summary>A null key keeps the stored one, but only when the server is the same.</summary>
    Task SaveAsync(SlineConnection connection, CancellationToken cancellationToken = default);

    Task RemoveAsync(CancellationToken cancellationToken = default);
}

/// <summary>Which addresses and keys are accepted, and when a stored key may be used.</summary>
public static class SlineConnectionRules
{
    public const string KeyPrefix = "slb_";

    /// <summary>https only, http for this machine; normalised without a trailing slash.</summary>
    public static bool TryNormalizeUrl(string? value, out string url)
    {
        url = string.Empty;
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text) || text.Contains('?') || text.Contains('#')
            || !Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || uri.UserInfo.Length > 0 || uri.Host.Length == 0)
        {
            return false;
        }

        var local = uri.Host is "localhost" or "127.0.0.1";
        if (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && local))
        {
            return false;
        }

        url = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        return true;
    }

    /// <summary>Same scheme, host and port: the only case in which a stored key may be sent without typing it again.</summary>
    public static bool SameServer(string first, string second) =>
        Uri.TryCreate(first, UriKind.Absolute, out var a) && Uri.TryCreate(second, UriKind.Absolute, out var b)
        && string.Equals(a.GetLeftPart(UriPartial.Authority), b.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);

    public static bool IsKey(string? key) =>
        key is not null && key.Length > KeyPrefix.Length && key.StartsWith(KeyPrefix, StringComparison.Ordinal)
        && key.All(c => c is > ' ' and <= '~');

    /// <summary>The connection the user means by an address and an optional key.</summary>
    public static Result<SlineConnection> Resolve(string? serverUrl, string? typedKey, SlineConnection? stored)
    {
        if (!TryNormalizeUrl(serverUrl, out var url))
        {
            return new Error("sline.url", SlineStoreTexts.InvalidUrl);
        }

        var key = typedKey?.Trim();
        if (string.IsNullOrEmpty(key))
        {
            return stored?.ApiKey is { } kept && SameServer(stored.ServerUrl, url)
                ? Result.Success(new SlineConnection(url, kept))
                : new Error("sline.key_required", SlineStoreTexts.KeyRequired);
        }

        return IsKey(key)
            ? Result.Success(new SlineConnection(url, key))
            : new Error("sline.key_format", SlineStoreTexts.KeyFormat);
    }
}
