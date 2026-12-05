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
/// Creates or updates a customer/supplier group. When defaults change on an existing group,
/// <see cref="ApplyMode"/> says whether existing members keep their current values (brief §7.3).
/// </summary>
public sealed record SavePartnerGroupCommand(
    Guid? Id,
    PartnerRoleType RoleType,
    string Code,
    string Name,
    Guid? ParentId,
    GroupDefaults Defaults,
    GroupDefaultsApplyMode ApplyMode = GroupDefaultsApplyMode.AllInheriting,
    uint RowVersion = 0);

public sealed class SavePartnerGroupHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<SavePartnerGroupCommand, Result<PartnerGroupDto>>
{
    public async Task<Result<PartnerGroupDto>> HandleAsync(SavePartnerGroupCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerGroupManage) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        if (await PartnerValidation.CheckAccountAsync(db, command.Defaults.AccountCode, cancellationToken) is { } accountError)
        {
            return accountError;
        }

        var normalized = (command.Code ?? string.Empty).Trim().ToUpperInvariant();
        if (await db.PartnerGroups.AnyAsync(g => g.RoleType == command.RoleType && g.CodeNormalized == normalized && g.Id != command.Id, cancellationToken))
        {
            return new Error("group.code_taken", PartnerTexts.GroupCodeTaken);
        }

        var all = await db.PartnerGroups.Where(g => g.RoleType == command.RoleType).ToListAsync(cancellationToken);
        var parent = command.ParentId is { } parentId ? all.FirstOrDefault(g => g.Id == parentId) : null;
        if (command.ParentId is not null && parent is null)
        {
            return new Error("group.not_found", PartnerTexts.GroupNotFound);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            PartnerGroup group;
            if (command.Id is null)
            {
                group = PartnerGroup.Create(command.RoleType, command.Code!, command.Name, parent, command.Defaults);
                db.PartnerGroups.Add(group);
            }
            else
            {
                group = all.FirstOrDefault(g => g.Id == command.Id) ?? throw new DomainException("group.not_found", PartnerTexts.GroupNotFound);
                db.Entry(group).Property(g => g.RowVersion).OriginalValue = command.RowVersion;
                if (parent is not null && IsDescendant(all, parent.Id, group.Id))
                {
                    throw new DomainException("group.parent_cycle", "Không thể chuyển nhóm vào nhóm con của chính nó.");
                }

                group.Rename(command.Code!, command.Name);
                group.SetParent(parent, SubtreeDepth(all, group.Id));
                RelevelChildren(all, group);

                var members = await db.PartnerRoles.Where(r => r.GroupId == group.Id).ToListAsync(cancellationToken);
                group.ChangeDefaults(command.Defaults, command.ApplyMode, members);
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            var count = await db.PartnerRoles.CountAsync(r => r.GroupId == group.Id, cancellationToken);
            return Result.Success(PartnerMapping.ToDto(group, count));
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
            return new Error("group.code_taken", PartnerTexts.GroupCodeTaken);
        }
    }

    private static bool IsDescendant(List<PartnerGroup> all, Guid candidate, Guid ancestor)
    {
        for (var current = all.FirstOrDefault(g => g.Id == candidate); current is not null; current = all.FirstOrDefault(g => g.Id == current.ParentId))
        {
            if (current.Id == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    private static int SubtreeDepth(List<PartnerGroup> all, Guid id)
    {
        var children = all.Where(g => g.ParentId == id).ToList();
        return children.Count == 0 ? 0 : 1 + children.Max(c => SubtreeDepth(all, c.Id));
    }

    private static void RelevelChildren(List<PartnerGroup> all, PartnerGroup parent)
    {
        foreach (var child in all.Where(g => g.ParentId == parent.Id))
        {
            child.SetParent(parent, SubtreeDepth(all, child.Id));
            RelevelChildren(all, child);
        }
    }
}

/// <summary>How many members a defaults change affects, for the "apply to" question.</summary>
public sealed record PreviewGroupDefaultsChangeQuery(Guid GroupId, GroupDefaults Defaults);

public sealed record GroupDefaultsChangePreview(bool Changed, int Members, int Overridden, IReadOnlyList<string> Changes);

public sealed class PreviewGroupDefaultsChangeHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<PreviewGroupDefaultsChangeQuery, Result<GroupDefaultsChangePreview>>
{
    public async Task<Result<GroupDefaultsChangePreview>> HandleAsync(PreviewGroupDefaultsChangeQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerGroupManage) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var group = await db.PartnerGroups.AsNoTracking().SingleOrDefaultAsync(g => g.Id == query.GroupId, cancellationToken);
        if (group is null)
        {
            return new Error("group.not_found", PartnerTexts.GroupNotFound);
        }

        var old = group.Defaults;
        var changed = query.Defaults with { AccountCode = string.IsNullOrWhiteSpace(query.Defaults.AccountCode) ? null : query.Defaults.AccountCode.Trim() };
        var changes = new List<string>();
        if (old.AccountCode != changed.AccountCode)
        {
            changes.Add($"TK công nợ: {old.AccountCode ?? "—"} → {changed.AccountCode ?? "—"}");
        }

        if (old.PaymentTermDays != changed.PaymentTermDays)
        {
            changes.Add($"Hạn nợ: {Days(old.PaymentTermDays)} → {Days(changed.PaymentTermDays)}");
        }

        if (old.CreditLimit != changed.CreditLimit)
        {
            changes.Add($"Hạn mức: {Money(old.CreditLimit)} → {Money(changed.CreditLimit)}");
        }

        var members = await db.PartnerRoles.AsNoTracking().Where(r => r.GroupId == group.Id).ToListAsync(cancellationToken);
        var (total, overridden) = PartnerGroup.CountAffected(old, changed, members);
        return Result.Success(new GroupDefaultsChangePreview(changes.Count > 0, total, overridden, changes));
    }

    private static string Days(int? days) => days is null ? "—" : $"{days} ngày";

    private static string Money(decimal? value) => value?.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")) ?? "—";
}

public sealed record SetPartnerGroupActiveCommand(Guid Id, bool IsActive);

public sealed class SetPartnerGroupActiveHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<SetPartnerGroupActiveCommand, Result>
{
    public async Task<Result> HandleAsync(SetPartnerGroupActiveCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerGroupManage) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        var group = await db.PartnerGroups.SingleOrDefaultAsync(g => g.Id == command.Id, cancellationToken);
        if (group is null)
        {
            return Result.Failure(new Error("group.not_found", PartnerTexts.GroupNotFound));
        }

        if (command.IsActive)
        {
            group.Activate();
        }
        else
        {
            group.Deactivate();
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>Deletes an empty group (no members, no subgroups).</summary>
public sealed record DeletePartnerGroupCommand(Guid Id);

public sealed class DeletePartnerGroupHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : ICommandHandler<DeletePartnerGroupCommand, Result>
{
    public async Task<Result> HandleAsync(DeletePartnerGroupCommand command, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerGroupManage) is { } forbidden)
        {
            return Result.Failure(forbidden);
        }

        await using var db = dbFactory.Create();
        var group = await db.PartnerGroups.SingleOrDefaultAsync(g => g.Id == command.Id, cancellationToken);
        if (group is null)
        {
            return Result.Failure(new Error("group.not_found", PartnerTexts.GroupNotFound));
        }

        var members = await db.PartnerRoles.CountAsync(r => r.GroupId == group.Id, cancellationToken);
        if (members > 0)
        {
            return Result.Failure(new Error("group.has_members", string.Format(CultureInfo.CurrentCulture, PartnerTexts.GroupHasMembers, members)));
        }

        if (await db.PartnerGroups.AnyAsync(g => g.ParentId == group.Id, cancellationToken))
        {
            return Result.Failure(new Error("group.has_children", PartnerTexts.GroupHasChildren));
        }

        db.PartnerGroups.Remove(group);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
