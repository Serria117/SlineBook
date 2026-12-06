using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Common;
using SlineBook.Domain.Partners;
using PermissionCodes = SlineBook.Domain.Security.Permissions;

namespace SlineBook.Application.Partners;

/// <summary>Customer/supplier/employee list: server-side filter, sort and paging (brief §7.4).</summary>
public sealed record ListPartnersQuery(PartnerFilter Filter, string? SortKey = null, bool SortDescending = false, int Skip = 0, int Take = 50);

public sealed class ListPartnersHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<ListPartnersQuery, Result<PagedResult<PartnerListItemDto>>>
{
    public const string SortCode = "code";
    public const string SortName = "name";
    public const string SortTaxCode = "tax";
    public const string SortGroup = "group";
    public const string SortTerm = "term";

    public async Task<Result<PagedResult<PartnerListItemDto>>> HandleAsync(ListPartnersQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var rows = await PartnerQueryable.FilterAsync(db, query.Filter, cancellationToken);
        var total = await rows.CountAsync(cancellationToken);

        rows = (query.SortKey, query.SortDescending) switch
        {
            (SortName, false) => rows.OrderBy(x => x.Partner.Name).ThenBy(x => x.Partner.CodeNormalized),
            (SortName, true) => rows.OrderByDescending(x => x.Partner.Name).ThenBy(x => x.Partner.CodeNormalized),
            (SortTaxCode, false) => rows.OrderBy(x => x.Partner.TaxCode).ThenBy(x => x.Partner.CodeNormalized),
            (SortTaxCode, true) => rows.OrderByDescending(x => x.Partner.TaxCode).ThenBy(x => x.Partner.CodeNormalized),
            (SortGroup, false) => rows.OrderBy(x => x.Group!.Name).ThenBy(x => x.Partner.CodeNormalized),
            (SortGroup, true) => rows.OrderByDescending(x => x.Group!.Name).ThenBy(x => x.Partner.CodeNormalized),
            (SortTerm, false) => rows.OrderBy(x => x.Role.PaymentTermDays ?? x.Group!.DefaultPaymentTermDays).ThenBy(x => x.Partner.CodeNormalized),
            (SortTerm, true) => rows.OrderByDescending(x => x.Role.PaymentTermDays ?? x.Group!.DefaultPaymentTermDays).ThenBy(x => x.Partner.CodeNormalized),
            (_, true) => rows.OrderByDescending(x => x.Partner.CodeNormalized),
            _ => rows.OrderBy(x => x.Partner.CodeNormalized),
        };

        var page = await rows
            .Skip(Math.Max(0, query.Skip))
            .Take(Math.Clamp(query.Take, 1, 500))
            .Select(x => new PartnerListItemDto(
                x.Partner.Id,
                x.Partner.Code,
                x.Partner.Name,
                x.Partner.Kind,
                x.Partner.TaxCode,
                x.Role.GroupId,
                x.Group == null ? null : x.Group.Name,
                x.Partner.Phone,
                x.Role.PaymentTermDays ?? (x.Group == null ? null : x.Group.DefaultPaymentTermDays),
                x.Role.PaymentTermDays == null,
                x.Partner.IsActive))
            .ToListAsync(cancellationToken);
        return Result.Success(new PagedResult<PartnerListItemDto>(page, total));
    }
}

/// <summary>A partner row joined with one of its roles and that role's group.</summary>
internal sealed class PartnerRow
{
    public required Partner Partner { get; init; }

    public required PartnerRole Role { get; init; }

    public PartnerGroup? Group { get; init; }
}

internal static class PartnerQueryable
{
    public static async Task<IQueryable<PartnerRow>> FilterAsync(IDatasetDbContext db, PartnerFilter filter, CancellationToken cancellationToken)
    {
        var roles = db.PartnerRoles.AsNoTracking().Where(r => r.Role == filter.Role);
        if (filter.Ungrouped)
        {
            roles = roles.Where(r => r.GroupId == null);
        }
        else if (filter.GroupId is { } groupId)
        {
            var groups = await db.PartnerGroups.AsNoTracking()
                .Where(g => g.RoleType == filter.Role)
                .Select(g => new { g.Id, g.ParentId })
                .ToListAsync(cancellationToken);
            var ids = new HashSet<Guid> { groupId };
            bool added;
            do
            {
                added = false;
                foreach (var g in groups.Where(g => g.ParentId is { } p && ids.Contains(p) && !ids.Contains(g.Id)))
                {
                    ids.Add(g.Id);
                    added = true;
                }
            }
            while (added);

            roles = roles.Where(r => r.GroupId != null && ids.Contains(r.GroupId.Value));
        }

        var rows =
            from r in roles
            join p in db.Partners.AsNoTracking() on r.PartnerId equals p.Id
            join g in db.PartnerGroups.AsNoTracking() on r.GroupId equals g.Id into groupJoin
            from g in groupJoin.DefaultIfEmpty()
            select new PartnerRow { Partner = p, Role = r, Group = g };

        rows = filter.Status switch
        {
            PartnerStatusFilter.Active => rows.Where(x => x.Partner.IsActive),
            PartnerStatusFilter.Inactive => rows.Where(x => !x.Partner.IsActive),
            _ => rows,
        };

        if (filter.MissingTaxCode)
        {
            rows = rows.Where(x => x.Partner.TaxCode == null);
        }

        foreach (var term in SearchText.Terms(filter.Search))
        {
            var pattern = term.Replace(" ", string.Empty, StringComparison.Ordinal);
            rows = rows.Where(x => x.Partner.SearchText.Contains(pattern));
        }

        return rows;
    }
}

public sealed record GetPartnerQuery(Guid Id);

public sealed class GetPartnerHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer, IPartnerUsageChecker usage)
    : IQueryHandler<GetPartnerQuery, Result<PartnerDetailDto>>
{
    public async Task<Result<PartnerDetailDto>> HandleAsync(GetPartnerQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var partner = await db.Partners.AsNoTracking()
            .Include(p => p.Roles)
            .Include(p => p.Contacts)
            .Include(p => p.BankAccounts)
            .Include(p => p.DeliveryAddresses)
            .SingleOrDefaultAsync(p => p.Id == query.Id, cancellationToken);
        if (partner is null)
        {
            return new Error("partner.not_found", PartnerTexts.NotFound);
        }

        var groupIds = partner.Roles.Where(r => r.GroupId != null).Select(r => r.GroupId!.Value).ToList();
        var groups = await db.PartnerGroups.AsNoTracking().Where(g => groupIds.Contains(g.Id)).ToDictionaryAsync(g => g.Id, cancellationToken);
        var employeeIds = partner.Roles.Where(r => r.EmployeeInChargeId != null).Select(r => r.EmployeeInChargeId!.Value).ToList();
        var employees = await db.Partners.AsNoTracking().Where(p => employeeIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => $"{p.Code} · {p.Name}", cancellationToken);

        var roles = partner.Roles
            .OrderBy(r => r.Role)
            .Select(r =>
            {
                var group = r.GroupId is { } id ? groups.GetValueOrDefault(id) : null;
                return new PartnerRoleDto(
                    r.Role,
                    r.GroupId,
                    group is null ? null : $"{group.Code} · {group.Name}",
                    r.AccountCode,
                    r.PaymentTermDays,
                    r.CreditLimit,
                    r.EmployeeInChargeId,
                    r.EmployeeInChargeId is { } e ? employees.GetValueOrDefault(e) : null,
                    group?.Defaults,
                    EffectiveRoleSettings.Of(r, group));
            })
            .ToList();

        return Result.Success(new PartnerDetailDto(
            partner.Id,
            partner.Code,
            partner.Kind,
            PartnerMapping.InfoOf(partner),
            partner.IsActive,
            roles,
            partner.Contacts.Select(c => new PartnerContactDto(c.FullName, c.Position, c.Phone, c.Email, c.ReceivesInvoice)).ToList(),
            partner.BankAccounts.Select(a => new PartnerBankAccountDto(a.AccountNumber, a.BankCode, a.BankName, a.Branch, a.AccountHolder, a.IsDefault)).ToList(),
            partner.DeliveryAddresses.Select(a => new PartnerDeliveryAddressDto(a.Address, a.ProvinceCode, a.WardCode, a.Recipient, a.Phone, a.IsDefault)).ToList(),
            await usage.CountAsync(db, partner.Id, cancellationToken),
            partner.CreatedAt,
            partner.CreatedBy,
            partner.UpdatedAt,
            partner.UpdatedBy,
            partner.RowVersion));
    }
}

internal static class PartnerMapping
{
    public static PartnerInfo InfoOf(Partner p) =>
        new(p.Name, p.ShortName, p.TaxCode, p.BudgetUnitCode, p.Address, p.ProvinceCode, p.WardCode, p.Phone, p.Email, p.InvoiceEmail, p.Website, p.Note);

    public static PartnerGroupDto ToDto(PartnerGroup g, int members) =>
        new(g.Id, g.RoleType, g.Code, g.Name, g.ParentId, g.Level, g.DefaultAccountCode, g.DefaultPaymentTermDays, g.DefaultCreditLimit, g.IsActive, members, g.RowVersion);
}

/// <summary>Next free automatic code for a role (shown pre-filled on the form; the final number is taken on save).</summary>
public sealed record SuggestPartnerCodeQuery(PartnerRoleType Role);

public sealed class SuggestPartnerCodeHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<SuggestPartnerCodeQuery, Result<string>>
{
    public async Task<Result<string>> HandleAsync(SuggestPartnerCodeQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var sequence = await db.CodeSequences.AsNoTracking().SingleOrDefaultAsync(s => s.EntityType == CodeSequence.ForRole(query.Role), cancellationToken);
        if (sequence is null)
        {
            return new Error("sequence.not_found", PartnerTexts.SequenceNotFound);
        }

        return Result.Success(await PartnerCodes.NextFreeAsync(db, sequence, cancellationToken));
    }
}

internal static class PartnerCodes
{
    /// <summary>Advances <paramref name="sequence"/> past codes already used (e.g. typed by hand) and returns the next free code.</summary>
    public static async Task<string> NextFreeAsync(IDatasetDbContext db, CodeSequence sequence, CancellationToken cancellationToken)
    {
        var code = sequence.Next();
        for (var guard = 0; guard < 10_000 && await db.Partners.AnyAsync(p => p.CodeNormalized == Partner.Normalize(code), cancellationToken); guard++)
        {
            sequence.Consume(code);
            code = sequence.Next();
        }

        return code;
    }
}

/// <summary>Group tree of one role type with direct member counts (the UI sums subtrees).</summary>
public sealed record ListPartnerGroupsQuery(PartnerRoleType RoleType, bool ActivePartnersOnly = true);

public sealed class ListPartnerGroupsHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<ListPartnerGroupsQuery, Result<PartnerGroupTree>>
{
    public async Task<Result<PartnerGroupTree>> HandleAsync(ListPartnerGroupsQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var groups = await db.PartnerGroups.AsNoTracking()
            .Where(g => g.RoleType == query.RoleType)
            .OrderBy(g => g.CodeNormalized)
            .ToListAsync(cancellationToken);
        var counts = await (
                from r in db.PartnerRoles
                join p in db.Partners on r.PartnerId equals p.Id
                where r.Role == query.RoleType && (!query.ActivePartnersOnly || p.IsActive)
                group r by r.GroupId into g
                select new { GroupId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var byGroup = counts.Where(c => c.GroupId != null).ToDictionary(c => c.GroupId!.Value, c => c.Count);
        return Result.Success(new PartnerGroupTree(
            groups.Select(g => PartnerMapping.ToDto(g, byGroup.GetValueOrDefault(g.Id))).ToList(),
            counts.Where(c => c.GroupId == null).Sum(c => c.Count),
            counts.Sum(c => c.Count)));
    }
}

/// <summary>Choices of the partner form: groups, accounts, employees, provinces and banks.</summary>
public sealed record GetPartnerLookupsQuery;

public sealed class GetPartnerLookupsHandler(
    IDatasetDbContextFactory dbFactory,
    IMasterDbContextFactory masterFactory,
    Authorizer authorizer,
    IClock clock,
    ITaxCodeLookupService taxLookup) : IQueryHandler<GetPartnerLookupsQuery, Result<PartnerLookups>>
{
    public async Task<Result<PartnerLookups>> HandleAsync(GetPartnerLookupsQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerView) is { } forbidden)
        {
            return forbidden;
        }

        await using var db = dbFactory.Create();
        var groups = await db.PartnerGroups.AsNoTracking().Where(g => g.IsActive).OrderBy(g => g.CodeNormalized).ToListAsync(cancellationToken);
        var accounts = await db.Accounts.AsNoTracking().Where(a => a.IsActive).OrderBy(a => a.Number)
            .Select(a => new LookupItem(a.Number, a.Name)).ToListAsync(cancellationToken);
        var employees = await (
                from r in db.PartnerRoles
                join p in db.Partners on r.PartnerId equals p.Id
                where r.Role == PartnerRoleType.Employee && p.IsActive
                orderby p.CodeNormalized
                select new PartnerOption(p.Id, p.Code, p.Name))
            .ToListAsync(cancellationToken);

        await using var master = masterFactory.Create();
        var today = clock.Today;
        var provinces = await master.AdminUnits.AsNoTracking()
            .Where(u => u.Level == 1 && u.ValidFrom <= today && (u.ValidTo == null || u.ValidTo >= today))
            .OrderBy(u => u.Name)
            .Select(u => new LookupItem(u.Code, u.Name))
            .ToListAsync(cancellationToken);
        var banks = await master.Banks.AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.ShortName)
            .Select(b => new LookupItem(b.Code, b.ShortName + " – " + b.Name)).ToListAsync(cancellationToken);

        return Result.Success(new PartnerLookups(
            groups.Where(g => g.RoleType == PartnerRoleType.Customer).Select(g => PartnerMapping.ToDto(g, 0)).ToList(),
            groups.Where(g => g.RoleType == PartnerRoleType.Supplier).Select(g => PartnerMapping.ToDto(g, 0)).ToList(),
            accounts,
            employees,
            provinces,
            banks,
            taxLookup.IsAvailable));
    }
}

/// <summary>Current wards of a province (two-level administrative structure).</summary>
public sealed record ListWardsQuery(string ProvinceCode);

public sealed class ListWardsHandler(IMasterDbContextFactory masterFactory, Authorizer authorizer, IClock clock)
    : IQueryHandler<ListWardsQuery, Result<IReadOnlyList<LookupItem>>>
{
    public async Task<Result<IReadOnlyList<LookupItem>>> HandleAsync(ListWardsQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerView) is { } forbidden)
        {
            return forbidden;
        }

        await using var master = masterFactory.Create();
        var today = clock.Today;
        var wards = await master.AdminUnits.AsNoTracking()
            .Where(u => u.Level == 2 && u.ParentCode == query.ProvinceCode && u.ValidFrom <= today && (u.ValidTo == null || u.ValidTo >= today))
            .OrderBy(u => u.Name)
            .Select(u => new LookupItem(u.Code, u.Name))
            .ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<LookupItem>>(wards);
    }
}

/// <summary>Other partners with the same tax code (a warning, never a hard block: brief §7.3).</summary>
public sealed record FindTaxCodeDuplicatesQuery(string TaxCode, Guid? ExceptPartnerId = null);

public sealed class FindTaxCodeDuplicatesHandler(IDatasetDbContextFactory dbFactory, Authorizer authorizer)
    : IQueryHandler<FindTaxCodeDuplicatesQuery, Result<TaxCodeCheckResult>>
{
    public async Task<Result<TaxCodeCheckResult>> HandleAsync(FindTaxCodeDuplicatesQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerView) is { } forbidden)
        {
            return forbidden;
        }

        var error = TaxCodeCheck.Validate(query.TaxCode);
        if (error is not null || string.IsNullOrWhiteSpace(query.TaxCode))
        {
            return Result.Success(new TaxCodeCheckResult(error, []));
        }

        await using var db = dbFactory.Create();
        var duplicates = await PartnerDuplicates.FindAsync(db, query.TaxCode, query.ExceptPartnerId, cancellationToken);
        return Result.Success(new TaxCodeCheckResult(null, duplicates));
    }
}

public sealed record TaxCodeCheckResult(string? FormatError, IReadOnlyList<PartnerOption> Duplicates);

internal static class PartnerDuplicates
{
    public static async Task<IReadOnlyList<PartnerOption>> FindAsync(IDatasetDbContext db, string taxCode, Guid? except, CancellationToken cancellationToken)
    {
        var value = taxCode.Replace(" ", string.Empty, StringComparison.Ordinal).Trim();
        return await db.Partners.AsNoTracking()
            .Where(p => p.TaxCode == value && p.Id != except)
            .OrderBy(p => p.CodeNormalized)
            .Select(p => new PartnerOption(p.Id, p.Code, p.Name))
            .Take(5)
            .ToListAsync(cancellationToken);
    }
}

/// <summary>Business information from the tax code.</summary>
public sealed record LookupTaxCodeQuery(string TaxCode);

public sealed class LookupTaxCodeHandler(ITaxCodeLookupService lookup, Authorizer authorizer)
    : IQueryHandler<LookupTaxCodeQuery, Result<TaxCodeInfo?>>
{
    public async Task<Result<TaxCodeInfo?>> HandleAsync(LookupTaxCodeQuery query, CancellationToken cancellationToken = default)
    {
        if (authorizer.Require(PermissionCodes.PartnerView) is { } forbidden)
        {
            return forbidden;
        }

        var clean = (query.TaxCode ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(clean))
        {
            return Result.Failure<TaxCodeInfo?>(Error.Validation(AppMessages.TaxCodeInvalid));
        }

        if (TaxCodeCheck.Validate(clean) is { } formatError)
        {
            return Result.Failure<TaxCodeInfo?>(Error.Validation(formatError));
        }

        return await lookup.LookupAsync(clean, cancellationToken);
    }
}
