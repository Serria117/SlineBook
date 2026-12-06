using SlineBook.Domain.Accounts;

namespace SlineBook.Domain.Vouchers;

/// <summary>A dataset's choice of account for a role, effective from a date (table <c>posting_role_override</c>).</summary>
public sealed record PostingRoleOverride(PostingRole Role, Guid AccountId, DateOnly EffectiveFrom);

public enum PostingRoleOutcome
{
    /// <summary>The role maps to a posting (leaf) account: <see cref="PostingRoleResolution.AccountId"/>.</summary>
    Resolved = 1,

    /// <summary>The mapped account has detail accounts in use: the line must pick one of the candidates (ADR-041).</summary>
    NeedsDetail = 2,

    /// <summary>No usable account: the regime has no default, or the account is missing or inactive.</summary>
    NotFound = 3,
}

/// <param name="AccountId">The account when <see cref="Outcome"/> is Resolved.</param>
/// <param name="ParentAccountId">The mapped account when <see cref="Outcome"/> is NeedsDetail.</param>
/// <param name="Candidates">Active leaf accounts below the mapped account, when NeedsDetail.</param>
public sealed record PostingRoleResolution(
    PostingRoleOutcome Outcome,
    Guid? AccountId = null,
    Guid? ParentAccountId = null,
    IReadOnlyList<Guid>? Candidates = null)
{
    public static PostingRoleResolution NotFound { get; } = new(PostingRoleOutcome.NotFound);
}

/// <summary>
/// Pure rules for finding the account of a posting role (ADR-037, ADR-041): the latest override effective on the
/// date, else the regime's default number; the result must be a leaf account, otherwise the line has to choose a
/// detail account.
/// </summary>
public static class PostingRoleResolver
{
    /// <summary>An account can be posted to when it is active and has no active detail account.</summary>
    public static bool IsPostable(Account account, IReadOnlyCollection<Account> accounts) =>
        account.IsActive && !accounts.Any(a => a.IsActive && a.ParentId == account.Id);

    /// <summary>Active leaf accounts below <paramref name="parent"/> (by number prefix), ordered by number.</summary>
    public static IReadOnlyList<Account> LeafDescendants(Account parent, IReadOnlyCollection<Account> accounts) =>
        accounts
            .Where(a => a.Id != parent.Id && Account.IsValidChildNumber(parent.Number, a.Number) && IsPostable(a, accounts))
            .OrderBy(a => a.Number, StringComparer.Ordinal)
            .ToList();

    public static PostingRoleResolution Resolve(
        PostingRole role,
        DateOnly date,
        IReadOnlyCollection<Account> accounts,
        IEnumerable<PostingRoleOverride> overrides,
        string? defaultNumber)
    {
        var chosen = overrides
            .Where(o => o.Role == role && o.EffectiveFrom <= date)
            .OrderByDescending(o => o.EffectiveFrom)
            .Select(o => accounts.FirstOrDefault(a => a.Id == o.AccountId && a.IsActive))
            .FirstOrDefault(a => a is not null)
            ?? (defaultNumber is null ? null : accounts.FirstOrDefault(a => a.IsActive && a.Number == defaultNumber));

        if (chosen is null)
        {
            return PostingRoleResolution.NotFound;
        }

        if (IsPostable(chosen, accounts))
        {
            return new PostingRoleResolution(PostingRoleOutcome.Resolved, AccountId: chosen.Id);
        }

        var candidates = LeafDescendants(chosen, accounts).Select(a => a.Id).ToList();
        return candidates.Count == 0
            ? PostingRoleResolution.NotFound
            : new PostingRoleResolution(PostingRoleOutcome.NeedsDetail, ParentAccountId: chosen.Id, Candidates: candidates);
    }
}
