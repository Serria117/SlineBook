using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SlineBook.Application.Persistence;
using SlineBook.Domain.Accounts;
using SlineBook.Domain.Policies;
using SlineBook.Regimes.Catalog;
using SlineBook.Regimes.Format;

namespace SlineBook.Infrastructure.Persistence.DatasetDb;

/// <summary>
/// Seeds a new dataset database: the chart of accounts copied from the chosen regime package (suggested TT99
/// detail accounts only on request, D10), the business profile and the initial accounting policies, effective
/// from the accounting start date. Partner code sequences follow in P4.
/// </summary>
public sealed class DatasetSeeder(CompanyDbContextProvider contexts, IRegimeCatalog regimes, ILogger<DatasetSeeder> logger) : IDatasetSeeder
{
    public async Task SeedAsync(string databaseName, DatasetSeedOptions options, CancellationToken cancellationToken = default)
    {
        var package = regimes.GetPackage(options.RegimeCode)
            ?? throw new InvalidOperationException($"Unknown regime {options.RegimeCode}.");
        if (package.Version != options.RegimeVersion)
        {
            throw new InvalidOperationException($"Package {package.Code} is version {package.Version}, expected {options.RegimeVersion}.");
        }

        await using var db = contexts.Create(databaseName);
        var accounts = BuildAccounts(package, options.IncludeSuggestedAccounts);
        db.Accounts.AddRange(accounts);

        var p = options.Policies;
        db.BusinessProfile.Add(BusinessProfile.Create(p.Sectors, p.QuantityDecimals, p.UnitPriceDecimals, p.ForeignAmountDecimals));
        foreach (var (kind, value) in p.Values())
        {
            db.AccountingPolicies.Add(new AccountingPolicy(kind, value, options.AccountingStartDate, "Thiết lập khi khởi tạo dữ liệu"));
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Seeded {Count} accounts ({Regime} {Version}) into {Database}", accounts.Count, package.Code, package.Version, databaseName);
    }

    public async Task<ChartUpgradeResult> UpgradeAsync(string databaseName, DatasetSeedOptions options, CancellationToken cancellationToken = default)
    {
        var package = regimes.GetPackage(options.RegimeCode)
            ?? throw new InvalidOperationException($"Unknown regime {options.RegimeCode}.");

        await using var db = contexts.Create(databaseName);
        var existing = await db.Accounts.ToListAsync(cancellationToken);
        var plan = PlanChartUpgrade(package, existing, includeSuggested: existing.Count == 0 && options.IncludeSuggestedAccounts);
        db.Accounts.AddRange(plan.Added);

        var profileCreated = false;
        if (!await db.BusinessProfile.AnyAsync(cancellationToken))
        {
            var p = options.Policies;
            db.BusinessProfile.Add(BusinessProfile.Create(p.Sectors, p.QuantityDecimals, p.UnitPriceDecimals, p.ForeignAmountDecimals));
            profileCreated = true;
        }

        var kinds = await db.AccountingPolicies.Select(x => x.Kind).Distinct().ToListAsync(cancellationToken);
        foreach (var (kind, value) in options.Policies.Values().Where(v => !kinds.Contains(v.Kind)))
        {
            db.AccountingPolicies.Add(new AccountingPolicy(kind, value, options.AccountingStartDate, "Mặc định khi nâng cấp dữ liệu"));
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Upgraded chart of {Database} to {Regime} {Version}: {Added} added, {Renamed} renamed",
            databaseName, package.Code, package.Version, plan.Added.Count, plan.Renamed);
        return new ChartUpgradeResult(plan.Added.Count, plan.Renamed, profileCreated);
    }

    /// <summary>
    /// Accounts of <paramref name="package"/> missing from <paramref name="existing"/> are created (when their
    /// parent exists); regime accounts get the package's name. User and suggested accounts are left untouched.
    /// </summary>
    public static (List<Account> Added, int Renamed) PlanChartUpgrade(RegimePackage package, IReadOnlyCollection<Account> existing, bool includeSuggested)
    {
        var byNumber = existing.ToDictionary(a => a.Number, StringComparer.Ordinal);
        var added = new List<Account>();
        var renamed = 0;
        foreach (var source in package.Accounts.OrderBy(a => a.Level).ThenBy(a => a.Number, StringComparer.Ordinal))
        {
            if (byNumber.TryGetValue(source.Number, out var current))
            {
                if (current.Origin == AccountOrigin.Regime && !source.Suggested && current.Name != source.Name)
                {
                    current.ApplyRegimeName(source.Name);
                    renamed++;
                }

                continue;
            }

            if (source.Suggested && !includeSuggested)
            {
                continue;
            }

            Account? parent = null;
            if (source.Parent is not null && !byNumber.TryGetValue(source.Parent, out parent))
            {
                continue;
            }

            var account = Account.FromRegime(source.Number, source.Name, source.Level, parent, source.Nature, source.Category,
                source.Suggested ? AccountOrigin.Suggested : AccountOrigin.Regime);
            byNumber[source.Number] = account;
            added.Add(account);
        }

        return (added, renamed);
    }

    /// <summary>Creates the dataset accounts of a package, parents before children.</summary>
    public static List<Account> BuildAccounts(RegimePackage package, bool includeSuggested)
    {
        var byNumber = new Dictionary<string, Account>(StringComparer.Ordinal);
        foreach (var source in package.Accounts.OrderBy(a => a.Level).ThenBy(a => a.Number, StringComparer.Ordinal))
        {
            if (source.Suggested && !includeSuggested)
            {
                continue;
            }

            var parent = source.Parent is null ? null : byNumber[source.Parent];
            byNumber[source.Number] = Account.FromRegime(
                source.Number,
                source.Name,
                source.Level,
                parent,
                source.Nature,
                source.Category,
                source.Suggested ? AccountOrigin.Suggested : AccountOrigin.Regime);
        }

        return byNumber.Values.ToList();
    }
}
