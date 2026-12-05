using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Common;
using SlineBook.Domain.Partners;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Partners;

/// <summary>
/// Creates (<see cref="Id"/> null) or updates a partner from the form (brief §7.4).
/// <see cref="AutoCode"/>: the user kept the suggested code, so the number is taken from the sequence inside the
/// save transaction (concurrent saves get different numbers). Otherwise <see cref="Code"/> is used as typed.
/// <see cref="ConfirmDuplicateTaxCode"/>: the user accepted the "same tax code" warning.
/// </summary>
public sealed record SavePartnerCommand(
    Guid? Id,
    string? Code,
    bool AutoCode,
    PartnerKind Kind,
    PartnerInfo Info,
    IReadOnlyList<PartnerRoleSettings> Roles,
    IReadOnlyList<PartnerContactDto>? Contacts = null,
    IReadOnlyList<PartnerBankAccountDto>? BankAccounts = null,
    IReadOnlyList<PartnerDeliveryAddressDto>? DeliveryAddresses = null,
    bool ConfirmDuplicateTaxCode = false,
    uint RowVersion = 0);

public sealed class SavePartnerHandler(
    IDatasetDbContextFactory dbFactory,
    Authorizer authorizer,
    IPartnerUsageChecker usage,
    TaxCodeOptions taxOptions) : ICommandHandler<SavePartnerCommand, Result<SavedPartner>>
{
    public async Task<Result<SavedPartner>> HandleAsync(SavePartnerCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(command.Id is null ? PermissionCodes.PartnerCreate : PermissionCodes.PartnerUpdate) is { } forbidden)
        {
            return forbidden;
        }

        if (TaxCodeCheck.Validate(command.Info.TaxCode, taxOptions) is { } taxError)
        {
            return new Error("partner.tax_code_format", taxError);
        }

        await using var db = dbFactory.Create();
        if (!command.ConfirmDuplicateTaxCode && !string.IsNullOrWhiteSpace(command.Info.TaxCode))
        {
            var duplicates = await PartnerDuplicates.FindAsync(db, command.Info.TaxCode, command.Id, cancellationToken);
            if (duplicates.Count > 0)
            {
                return new Error("partner.tax_code_duplicate", string.Format(
                    CultureInfo.CurrentCulture, PartnerTexts.TaxCodeDuplicate, command.Info.TaxCode.Trim(), string.Join(", ", duplicates.Select(d => $"{d.Code} – {d.Name}"))));
            }
        }

        if (await PartnerValidation.CheckRolesAsync(db, command.Roles, cancellationToken) is { } roleError)
        {
            return roleError;
        }

        var groups = await PartnerValidation.GroupsAsync(db, command.Roles, cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            Partner partner;
            if (command.Id is null)
            {
                var created = await CreateAsync(db, command, cancellationToken);
                if (created.IsFailure)
                {
                    return created.Error!;
                }

                partner = created.Value;
            }
            else
            {
                var loaded = await db.Partners
                    .Include(p => p.Roles)
                    .Include(p => p.Contacts)
                    .Include(p => p.BankAccounts)
                    .Include(p => p.DeliveryAddresses)
                    .SingleOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
                if (loaded is null)
                {
                    return new Error("partner.not_found", PartnerTexts.NotFound);
                }

                partner = loaded;
                db.Entry(partner).Property(p => p.RowVersion).OriginalValue = command.RowVersion;
                var code = (command.Code ?? string.Empty).Trim();
                if (!string.Equals(code, partner.Code, StringComparison.Ordinal))
                {
                    var references = await usage.CountAsync(db, partner.Id, cancellationToken);
                    if (references > 0)
                    {
                        return new Error("partner.code_locked", string.Format(CultureInfo.CurrentCulture, PartnerTexts.CodeLocked, references));
                    }

                    if (await PartnerValidation.CodeTakenAsync(db, code, partner.Id, command.Roles[0].Role, cancellationToken) is { } taken)
                    {
                        return taken;
                    }

                    partner.ChangeCode(code);
                    var sequence = await db.LockCodeSequenceAsync(CodeSequence.ForRole(command.Roles[0].Role), cancellationToken);
                    sequence?.Consume(partner.Code);
                }

                partner.Update(command.Kind, command.Info);
            }

            partner.SetRoles(command.Roles, groups);
            partner.ReplaceContacts((command.Contacts ?? []).Select(c => new PartnerContact(c.FullName, c.Position, c.Phone, c.Email, c.ReceivesInvoice)));
            partner.ReplaceBankAccounts((command.BankAccounts ?? []).Select(a => new PartnerBankAccount(a.AccountNumber, a.BankCode, a.BankName, a.Branch, a.AccountHolder, a.IsDefault)));
            partner.ReplaceDeliveryAddresses((command.DeliveryAddresses ?? []).Select(a => new PartnerDeliveryAddress(a.Address, a.ProvinceCode, a.WardCode, a.Recipient, a.Phone, a.IsDefault)));

            if (command.Id is not null)
            {
                // Always update the partner row, so the row-version check also covers edits of child rows only.
                db.Entry(partner).State = EntityState.Modified;
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success(new SavedPartner(partner.Id, partner.Code, partner.RowVersion));
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new Error("concurrency", AppMessages.ConcurrencyConflict);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            return new Error("partner.code_taken", PartnerTexts.CodeTakenRetry);
        }
    }

    private static async Task<Result<Partner>> CreateAsync(IDatasetDbContext db, SavePartnerCommand command, CancellationToken cancellationToken)
    {
        var firstRole = command.Roles.Count > 0 ? command.Roles[0].Role : PartnerRoleType.Customer;
        var sequence = await db.LockCodeSequenceAsync(CodeSequence.ForRole(firstRole), cancellationToken);
        string code;
        if (command.AutoCode || string.IsNullOrWhiteSpace(command.Code))
        {
            if (sequence is null)
            {
                return new Error("sequence.not_found", PartnerTexts.SequenceNotFound);
            }

            code = await PartnerCodes.NextFreeAsync(db, sequence, cancellationToken);
        }
        else
        {
            code = command.Code.Trim();
            if (await PartnerValidation.CodeTakenAsync(db, code, null, firstRole, cancellationToken) is { } taken)
            {
                return taken;
            }
        }

        var partner = Partner.Create(code, command.Kind, command.Info);
        sequence?.Consume(code);
        db.Partners.Add(partner);
        return Result.Success(partner);
    }
}

internal static class PartnerValidation
{
    /// <summary>Error "code taken" carrying the next free code as a new suggestion.</summary>
    public static async Task<Error?> CodeTakenAsync(IDatasetDbContext db, string code, Guid? except, PartnerRoleType role, CancellationToken cancellationToken)
    {
        var normalized = Partner.Normalize(code);
        if (!await db.Partners.AnyAsync(p => p.CodeNormalized == normalized && p.Id != except, cancellationToken))
        {
            return null;
        }

        var sequence = await db.CodeSequences.AsNoTracking().SingleOrDefaultAsync(s => s.EntityType == CodeSequence.ForRole(role), cancellationToken);
        var suggestion = sequence is null ? string.Empty : await PartnerCodes.NextFreeAsync(db, sequence, cancellationToken);
        return new Error("partner.code_taken", string.Format(CultureInfo.CurrentCulture, PartnerTexts.CodeTaken, code, suggestion));
    }

    /// <summary>Accounts must exist and be active in the dataset's chart; the employee in charge must be an employee.</summary>
    public static async Task<Error?> CheckRolesAsync(IDatasetDbContext db, IReadOnlyList<PartnerRoleSettings> roles, CancellationToken cancellationToken)
    {
        foreach (var account in roles.Select(r => r.AccountCode?.Trim()).Where(a => !string.IsNullOrEmpty(a)).Distinct())
        {
            if (await CheckAccountAsync(db, account, cancellationToken) is { } error)
            {
                return error;
            }
        }

        var employeeIds = roles.Where(r => r.EmployeeInChargeId != null).Select(r => r.EmployeeInChargeId!.Value).Distinct().ToList();
        if (employeeIds.Count > 0)
        {
            var employees = await db.PartnerRoles.CountAsync(r => employeeIds.Contains(r.PartnerId) && r.Role == PartnerRoleType.Employee, cancellationToken);
            if (employees != employeeIds.Count)
            {
                return new Error("partner.employee_invalid", PartnerTexts.EmployeeInvalid);
            }
        }

        return null;
    }

    public static async Task<Error?> CheckAccountAsync(IDatasetDbContext db, string? account, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(account))
        {
            return null;
        }

        var number = account.Trim();
        return await db.Accounts.AnyAsync(a => a.Number == number && a.IsActive, cancellationToken)
            ? null
            : new Error("partner.account_invalid", string.Format(CultureInfo.CurrentCulture, PartnerTexts.AccountInvalid, number));
    }

    public static async Task<IReadOnlyDictionary<Guid, PartnerGroup>> GroupsAsync(IDatasetDbContext db, IEnumerable<PartnerRoleSettings> roles, CancellationToken cancellationToken)
    {
        var ids = roles.Where(r => r.GroupId != null).Select(r => r.GroupId!.Value).Distinct().ToList();
        return ids.Count == 0
            ? new Dictionary<Guid, PartnerGroup>()
            : await db.PartnerGroups.AsNoTracking().Where(g => ids.Contains(g.Id)).ToDictionaryAsync(g => g.Id, cancellationToken);
    }
}

/// <summary>"Ngừng theo dõi" / "Theo dõi lại" for one or more partners.</summary>
public sealed record SetPartnersActiveCommand(IReadOnlyCollection<Guid> Ids, bool IsActive);

public sealed class SetPartnersActiveHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<SetPartnersActiveCommand, Result<int>>
{
    public async Task<Result<int>> HandleAsync(SetPartnersActiveCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerDeactivate) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var partners = await db.Partners.Where(p => command.Ids.Contains(p.Id) && p.IsActive != command.IsActive).ToListAsync(cancellationToken);
        foreach (var partner in partners)
        {
            if (command.IsActive)
            {
                partner.Activate();
            }
            else
            {
                partner.Deactivate();
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success(partners.Count);
    }
}

/// <summary>Deletes a partner that no voucher references (brief §7.3).</summary>
public sealed record DeletePartnerCommand(Guid Id);

public sealed class DeletePartnerHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer, IPartnerUsageChecker usage)
    : ICommandHandler<DeletePartnerCommand, Result>
{
    public async Task<Result> HandleAsync(DeletePartnerCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerDelete) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        var partner = await db.Partners.SingleOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (partner is null)
        {
            return Result.Failure(new Error("partner.not_found", PartnerTexts.NotFound));
        }

        var references = await usage.CountAsync(db, partner.Id, cancellationToken);
        if (references > 0)
        {
            return Result.Failure(new Error("partner.in_use", string.Format(CultureInfo.CurrentCulture, PartnerTexts.CannotDelete, references)));
        }

        db.Partners.Remove(partner);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>"Chuyển nhóm": moves partners of one role into a group (null = "Chưa phân nhóm").</summary>
public sealed record MovePartnersToGroupCommand(IReadOnlyCollection<Guid> Ids, PartnerRoleType Role, Guid? GroupId);

public sealed class MovePartnersToGroupHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<MovePartnersToGroupCommand, Result<int>>
{
    public async Task<Result<int>> HandleAsync(MovePartnersToGroupCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerUpdate) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        PartnerGroup? group = null;
        if (command.GroupId is { } groupId)
        {
            group = await db.PartnerGroups.AsNoTracking().SingleOrDefaultAsync(g => g.Id == groupId, cancellationToken);
            if (group is null)
            {
                return new Error("group.not_found", PartnerTexts.GroupNotFound);
            }

            if (!group.IsActive)
            {
                return new Error("group.inactive", string.Format(CultureInfo.CurrentCulture, PartnerTexts.GroupInactive, group.Name));
            }
        }

        var partners = await db.Partners.Include(p => p.Roles).Where(p => command.Ids.Contains(p.Id)).ToListAsync(cancellationToken);
        try
        {
            foreach (var partner in partners)
            {
                partner.MoveToGroup(command.Role, group);
            }
        }
        catch (DomainException ex)
        {
            return new Error(ex.Code, ex.Message);
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success(partners.Count);
    }
}

/// <summary>
/// "Gộp đối tượng" (brief §7.3, use case and interface only in P4): moves every reference of <see cref="FromId"/>
/// to <see cref="IntoId"/> through the registered <see cref="IPartnerReferenceSource"/>s, then stops tracking FromId.
/// </summary>
public sealed record MergePartnersCommand(Guid FromId, Guid IntoId);

public sealed class MergePartnersHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer, IEnumerable<IPartnerReferenceSource> sources)
    : ICommandHandler<MergePartnersCommand, Result>
{
    public async Task<Result> HandleAsync(MergePartnersCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerUpdate) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        if (command.FromId == command.IntoId)
        {
            return Result.Failure(new Error("partner.merge_same", PartnerTexts.MergeSame));
        }

        await using var db = dbFactory.Create();
        var from = await db.Partners.SingleOrDefaultAsync(p => p.Id == command.FromId, cancellationToken);
        if (from is null || !await db.Partners.AnyAsync(p => p.Id == command.IntoId, cancellationToken))
        {
            return Result.Failure(new Error("partner.not_found", PartnerTexts.NotFound));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        foreach (var source in sources)
        {
            await source.ReassignAsync(db, command.FromId, command.IntoId, cancellationToken);
        }

        from.Deactivate();
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }
}
