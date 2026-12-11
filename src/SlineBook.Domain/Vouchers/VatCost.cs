using System.Globalization;

namespace SlineBook.Domain.Vouchers;

/// <summary>
/// Input tax that may not be claimed is part of the cost of what carried it (ADR-063): each rate goes to the lines
/// taxed at that rate, in proportion to their amounts.
/// </summary>
public static class VatCost
{
    public const int KeyMaxLength = 10;

    public static string KeyOf(VatCategory category, decimal percent) => category switch
    {
        VatCategory.Exempt => "KCT",
        VatCategory.NotDeclared => "KKKNT",
        _ => percent.ToString("0.##", CultureInfo.InvariantCulture),
    };

    /// <summary>
    /// Share of <paramref name="tax"/> per account. Lines of the same rate take it; when none says its rate, as on a
    /// voucher entered by hand, the lines without one do, and failing that every line. Rounding goes to the largest share.
    /// </summary>
    public static IReadOnlyList<(Guid AccountId, decimal Amount)> Split(
        decimal tax, string key, IReadOnlyList<(Guid AccountId, decimal Amount, string? VatKey)> lines)
    {
        var targets = lines.Where(l => l.VatKey == key).ToList();
        if (targets.Count == 0)
        {
            targets = lines.Where(l => l.VatKey is null).ToList();
        }

        if (targets.Count == 0)
        {
            targets = lines.ToList();
        }

        var accounts = targets.GroupBy(l => l.AccountId).Select(g => (AccountId: g.Key, Amount: g.Sum(l => l.Amount))).ToList();
        var total = accounts.Sum(a => a.Amount);
        if (accounts.Count == 0 || total <= 0m)
        {
            return [];
        }

        var largest = accounts.IndexOf(accounts.MaxBy(a => a.Amount));
        var shares = accounts.Select(a => (a.AccountId, Amount: Math.Floor(tax * a.Amount / total))).ToList();
        shares[largest] = (shares[largest].AccountId, shares[largest].Amount + tax - shares.Sum(s => s.Amount));
        return shares.Where(s => s.Amount > 0m).ToList();
    }
}
