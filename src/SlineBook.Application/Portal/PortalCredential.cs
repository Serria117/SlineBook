namespace SlineBook.Application.Portal;

/// <summary>The e-invoice portal account of one company; the password is absent when only the user name is known.</summary>
public sealed record PortalCredential(string Username, string? Password);

/// <summary>
/// Remembers the e-invoice portal account of each company. The password is protected for the current Windows user and
/// kept outside the dataset database, so a backup, restore or move to another machine never carries it (ADR-062).
/// </summary>
public interface IPortalCredentialStore
{
    Task<PortalCredential?> FindAsync(Guid companyId, CancellationToken cancellationToken = default);

    /// <summary>Saves the account. A null password keeps the one already stored.</summary>
    Task SaveAsync(Guid companyId, PortalCredential credential, CancellationToken cancellationToken = default);

    Task RemoveAsync(Guid companyId, CancellationToken cancellationToken = default);
}
