using SlineBook.Domain.Master;

namespace SlineBook.Application.Security;

public enum PasswordCheck
{
    Failed,
    Success,

    /// <summary>Correct, but the hash uses old parameters and should be replaced.</summary>
    SuccessRehashNeeded,
}

/// <summary>Password hashing (implemented with <c>PasswordHasher</c> from Microsoft.Extensions.Identity.Core).</summary>
public interface IPasswordHashService
{
    string Hash(AppUser user, string password);

    PasswordCheck Verify(AppUser user, string password);
}
