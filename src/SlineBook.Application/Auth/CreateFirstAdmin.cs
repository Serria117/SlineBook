using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Master;

namespace SlineBook.Application.Auth;

/// <summary>Creates the first system administrator right after the master database is initialized.</summary>
public sealed record CreateFirstAdminCommand(string UserName, string DisplayName, string Password, string ConfirmPassword);

public sealed class CreateFirstAdminValidator : AbstractValidator<CreateFirstAdminCommand>
{
    public const int MinPasswordLength = 8;

    public CreateFirstAdminValidator()
    {
        RuleFor(c => c.UserName).NotEmpty().WithMessage(AppMessages.UserNameRequired);
        RuleFor(c => c.Password).MinimumLength(MinPasswordLength).WithMessage(AppMessages.PasswordTooShort);
        RuleFor(c => c.ConfirmPassword).Equal(c => c.Password).WithMessage(AppMessages.PasswordMismatch);
    }
}

public sealed class CreateFirstAdminHandler(
    IMasterDbContextFactory dbFactory,
    IPasswordHashService passwordHasher,
    IClock clock) : ICommandHandler<CreateFirstAdminCommand, Result<Guid>>
{
    public async Task<Result<Guid>> HandleAsync(CreateFirstAdminCommand command, CancellationToken cancellationToken = default)
    {
        var validation = await new CreateFirstAdminValidator().ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return Error.Validation(validation.Errors[0].ErrorMessage);
        }

        await using var db = dbFactory.Create();
        if (await db.Users.AnyAsync(u => u.IsSystemAdmin, cancellationToken))
        {
            return new Error("auth.admin_exists", AppMessages.AdminAlreadyExists);
        }

        var user = new AppUser(command.UserName, command.DisplayName, isSystemAdmin: true)
        {
            CreatedAt = clock.Now,
            CreatedBy = "setup",
        };
        user.SetPasswordHash(passwordHasher.Hash(user, command.Password));
        db.Users.Add(user);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success(user.Id);
    }
}
