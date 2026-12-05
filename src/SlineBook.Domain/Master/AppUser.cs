using SlineBook.Domain.Common;

namespace SlineBook.Domain.Master;

/// <summary>Application user stored in <c>sline_master</c>. Password is stored as a PBKDF2 hash only.</summary>
public sealed class AppUser : AuditableEntity
{
    private AppUser()
    {
    }

    public AppUser(string userName, string displayName, bool isSystemAdmin)
    {
        UserName = NormalizeUserName(userName);
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? UserName : displayName.Trim();
        IsSystemAdmin = isSystemAdmin;
        IsActive = true;
    }

    /// <summary>Login name, stored lower-case and unique.</summary>
    public string UserName { get; private set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string PasswordHash { get; private set; } = string.Empty;

    /// <summary>System administrators see every dataset of every company and hold every permission.</summary>
    public bool IsSystemAdmin { get; set; }

    public bool IsActive { get; set; }

    public DateTimeOffset? LastLoginAt { get; set; }

    public void SetPasswordHash(string hash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hash);
        PasswordHash = hash;
    }

    public static string NormalizeUserName(string userName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userName);
        return userName.Trim().ToLowerInvariant();
    }
}
