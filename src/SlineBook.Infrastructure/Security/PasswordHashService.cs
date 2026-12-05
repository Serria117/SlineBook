using Microsoft.AspNetCore.Identity;
using SlineBook.Application.Security;
using SlineBook.Domain.Master;

namespace SlineBook.Infrastructure.Security;

/// <summary>PBKDF2 hashing via ASP.NET Core Identity's <see cref="PasswordHasher{TUser}"/> (brief §8, P1).</summary>
public sealed class PasswordHashService : IPasswordHashService
{
    private readonly PasswordHasher<AppUser> _hasher = new();

    public string Hash(AppUser user, string password) => _hasher.HashPassword(user, password);

    public PasswordCheck Verify(AppUser user, string password) =>
        _hasher.VerifyHashedPassword(user, user.PasswordHash, password) switch
        {
            PasswordVerificationResult.Success => PasswordCheck.Success,
            PasswordVerificationResult.SuccessRehashNeeded => PasswordCheck.SuccessRehashNeeded,
            _ => PasswordCheck.Failed,
        };
}
