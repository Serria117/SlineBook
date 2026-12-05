using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Master;

namespace SlineBook.Application.Auth;

public sealed record LoginCommand(string UserName, string Password);

/// <summary>Verifies credentials against <c>sline_master</c> and signs the user in to this application session.</summary>
public sealed class LoginHandler(
    IMasterDbContextFactory dbFactory,
    IPasswordHashService passwordHasher,
    ICurrentSession session,
    IClock clock) : ICommandHandler<LoginCommand, Result<SignedInUser>>
{
    public async Task<Result<SignedInUser>> HandleAsync(LoginCommand command, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(command.UserName))
        {
            return Error.Validation(AppMessages.UserNameRequired);
        }

        var userName = AppUser.NormalizeUserName(command.UserName);
        await using var db = dbFactory.Create();
        var user = await db.Users.SingleOrDefaultAsync(u => u.UserName == userName, cancellationToken);

        // Same message for "unknown user" and "wrong password" so user names cannot be probed.
        if (user is null)
        {
            return new Error("auth.login_failed", AppMessages.LoginFailed);
        }

        var check = passwordHasher.Verify(user, command.Password ?? string.Empty);
        if (check == PasswordCheck.Failed)
        {
            return new Error("auth.login_failed", AppMessages.LoginFailed);
        }

        if (!user.IsActive)
        {
            return new Error("auth.user_inactive", AppMessages.UserInactive);
        }

        if (check == PasswordCheck.SuccessRehashNeeded)
        {
            user.SetPasswordHash(passwordHasher.Hash(user, command.Password!));
        }

        user.LastLoginAt = clock.Now;
        await db.SaveChangesAsync(cancellationToken);

        var signedIn = new SignedInUser(user.Id, user.UserName, user.DisplayName, user.IsSystemAdmin);
        session.SignIn(signedIn);
        return Result.Success(signedIn);
    }
}
