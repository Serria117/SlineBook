namespace SlineBook.Domain.Vouchers;

/// <summary>
/// Debit accounts a purchase invoice line may use (owner decision 2026-12-09). Matched by account-number prefix, so
/// it holds for TT133, TT200 and TT99 and for detail accounts; an account the regime lacks simply never shows.
/// </summary>
public static class PurchaseDebitAccounts
{
    /// <summary>Goods, services and expenses: stock, prepaid, work in progress, production and period costs.</summary>
    private static readonly string[] Goods = ["151", "152", "153", "154", "156", "242", "611", "621", "623", "627", "641", "642", "811"];

    /// <summary>Invoice ticked as fixed-asset purchase (input VAT on 1332): fixed and investment assets, construction in progress.</summary>
    private static readonly string[] FixedAssets = ["211", "213", "215", "217", "241"];

    public static bool IsAllowed(string accountNumber, bool isFixedAsset)
    {
        var roots = isFixedAsset ? FixedAssets : Goods;
        return roots.Any(r => accountNumber.StartsWith(r, StringComparison.Ordinal));
    }
}
