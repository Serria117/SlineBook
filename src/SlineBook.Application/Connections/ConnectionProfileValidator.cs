using FluentValidation;
using SlineBook.Application.Common;

namespace SlineBook.Application.Connections;

public sealed class ConnectionProfileValidator : AbstractValidator<ConnectionProfile>
{
    public ConnectionProfileValidator()
    {
        RuleFor(p => p.Name).NotEmpty().WithMessage(AppMessages.ProfileNameRequired);
        RuleFor(p => p.Host).NotEmpty().WithMessage(AppMessages.HostRequired);
        RuleFor(p => p.Port).InclusiveBetween(1, 65535).WithMessage(AppMessages.PortInvalid);
        RuleFor(p => p.Username).NotEmpty().WithMessage(AppMessages.DbUserRequired);
    }
}
