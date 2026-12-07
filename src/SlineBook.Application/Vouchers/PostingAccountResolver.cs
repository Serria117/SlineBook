using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Persistence;
using SlineBook.Domain.Vouchers;
using SlineBook.Regimes.Format;

namespace SlineBook.Application.Vouchers;

/// <summary>
/// Turns posting roles (ADR-032) into leaf account ids for the open dataset: the dataset's own override valid on the
/// date, else the owner-approved default of its regime (<c>posting_roles.json</c>). A role whose account has children
/// asks the user to pick a leaf account instead of guessing (ADR-041).
/// </summary>
public sealed class PostingAccountResolver(IDatasetContext context)
{
    private static readonly Lazy<PostingRoleMap> Map = new(PostingRoleMap.LoadBuiltIn);

    /// <summary>The account number the dataset's regime maps the role to by default.</summary>
    public string? DefaultNumber(PostingRole role) =>
        Map.Value.DefaultAccount(context.Session?.RegimeCode ?? throw new InvalidOperationException("No dataset is open in this scope."), role);

    public async Task<Result<IReadOnlyDictionary<PostingRole, Guid>>> ResolveAsync(
        IDatasetDbContext db,
        DateOnly date,
        IEnumerable<PostingRole> roles,
        CancellationToken cancellationToken = default)
    {
        var regime = context.Session?.RegimeCode ?? throw new InvalidOperationException("No dataset is open in this scope.");
        var accounts = await db.Accounts.AsNoTracking().ToListAsync(cancellationToken);
        var overrides = (await db.PostingRoleSettings.AsNoTracking().ToListAsync(cancellationToken))
            .Select(o => new PostingRoleOverride(o.Role, o.AccountId, o.EffectiveFrom))
            .ToList();

        var result = new Dictionary<PostingRole, Guid>();
        foreach (var role in roles.Distinct())
        {
            var resolution = PostingRoleResolver.Resolve(role, date, accounts, overrides, Map.Value.DefaultAccount(regime, role));
            switch (resolution.Outcome)
            {
                case PostingRoleOutcome.Resolved:
                    result[role] = resolution.AccountId!.Value;
                    break;
                case PostingRoleOutcome.NeedsDetail:
                    var parent = accounts.First(a => a.Id == resolution.ParentAccountId);
                    return new Error("posting_role.needs_detail", string.Format(System.Globalization.CultureInfo.CurrentCulture, VoucherTexts.RoleNeedsDetail, parent.Number, role));
                default:
                    return new Error("posting_role.not_found", string.Format(System.Globalization.CultureInfo.CurrentCulture, VoucherTexts.RoleNotFound, role));
            }
        }

        return Result.Success<IReadOnlyDictionary<PostingRole, Guid>>(result);
    }
}
