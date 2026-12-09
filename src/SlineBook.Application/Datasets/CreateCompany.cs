using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Master;
using SlineBook.Domain.TaxCodes;

namespace SlineBook.Application.Datasets;

/// <summary>"Thêm doanh nghiệp" on the login screen. Datasets are created afterwards for an existing company.</summary>
public sealed record CreateCompanyCommand(string Name, string? TaxCode, string? Address);

public sealed class CreateCompanyValidator : AbstractValidator<CreateCompanyCommand>
{
    public CreateCompanyValidator()
    {
        RuleFor(c => c.Name).NotEmpty().WithMessage(AppMessages.CompanyNameRequired);
        RuleFor(c => c.TaxCode)
            .Must(t => string.IsNullOrWhiteSpace(t) || Domain.TaxCodes.TaxCode.TryParse(t, out _))
            .WithMessage(AppMessages.TaxCodeInvalid);
    }
}

public sealed class CreateCompanyHandler(IMasterDbContextFactory dbFactory, ICurrentSession session)
    : ICommandHandler<CreateCompanyCommand, Result<CompanyOption>>
{
    public async Task<Result<CompanyOption>> HandleAsync(CreateCompanyCommand command, CancellationToken cancellationToken = default)
    {
        if (new Authorizer(session).RequireSystemAdmin() is { } forbidden)
        {
            return forbidden;
        }

        var validation = await new CreateCompanyValidator().ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return Error.Validation(validation.Errors[0].ErrorMessage);
        }

        var taxCode = string.IsNullOrWhiteSpace(command.TaxCode) ? null : TaxCode.Parse(command.TaxCode);
        await using var db = dbFactory.Create();
        if (taxCode is not null && await db.Companies.AnyAsync(c => c.TaxCode == taxCode.Value, cancellationToken))
        {
            return new Error("company.tax_code_taken", AppMessages.CompanyTaxCodeTaken);
        }

        var company = new Company(command.Name, taxCode, command.Address);
        db.Companies.Add(company);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success(new CompanyOption(company.Id, company.Name, company.TaxCode, company.Address, 0));
    }
}
