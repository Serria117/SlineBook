using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace SlineBook.Infrastructure.Connections;

/// <summary>Encrypts small secrets at rest. Production uses DPAPI; tests use a fake.</summary>
public interface ISecretProtector
{
    string Protect(string plaintext);

    string Unprotect(string protectedValue);
}

/// <summary>
/// Windows DPAPI, scope CurrentUser (brief §4.3): only the same Windows user on the same machine can decrypt.
/// The entropy value ties the ciphertext to SlineBook.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiSecretProtector : ISecretProtector
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("SlineBook.ConnectionProfile.v1");

    public string Protect(string plaintext)
    {
        var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(plaintext), Entropy, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(bytes);
    }

    public string Unprotect(string protectedValue)
    {
        var bytes = ProtectedData.Unprotect(Convert.FromBase64String(protectedValue), Entropy, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(bytes);
    }
}
