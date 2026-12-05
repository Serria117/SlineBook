namespace SlineBook.Domain.Security;

/// <summary>Built-in roles seeded into the master database.</summary>
public static class SystemRoles
{
    /// <summary>Accountant: full rights on the business data of the datasets they are assigned to.</summary>
    public const string Accountant = "ACCOUNTANT";

    /// <summary>Read-only access to the datasets they are assigned to.</summary>
    public const string Viewer = "VIEWER";
}
