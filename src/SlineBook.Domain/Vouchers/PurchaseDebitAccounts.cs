namespace SlineBook.Domain.Vouchers;

/// <summary>
/// Debit accounts a purchase voucher line may use (owner decisions 2026-12-09). Matched by account-number prefix, so
/// it holds for TT133, TT200 and TT99 and for detail accounts; an account the regime lacks simply never shows.
/// </summary>
public static class PurchaseDebitAccounts
{
    /// <summary>Goods: stock, materials, tools, goods in transit and periodic purchases.</summary>
    private static readonly string[] Goods = ["151", "152", "153", "156", "611"];

    /// <summary>Goods ticked as fixed-asset purchase (input VAT on 1332): fixed and investment assets, construction in progress.</summary>
    private static readonly string[] FixedAssets = ["211", "213", "215", "217", "241"];

    /// <summary>Services and costs: work in progress, prepaid, production and period costs, other costs. No assets.</summary>
    private static readonly string[] Services = ["154", "242", "621", "623", "627", "641", "642", "811"];

    public static bool IsAllowed(string accountNumber, TradeKind kind, bool isFixedAsset)
    {
        var roots = kind == TradeKind.Services ? Services : isFixedAsset ? FixedAssets : Goods;
        return roots.Any(r => accountNumber.StartsWith(r, StringComparison.Ordinal));
    }

    /// <summary>
    /// The kind of a voucher saved before the kind existed: services when every line is a services account,
    /// goods otherwise (owner decision 2026-12-09).
    /// </summary>
    public static TradeKind Infer(IEnumerable<string> debitAccountNumbers)
    {
        var numbers = debitAccountNumbers.ToList();
        return numbers.Count > 0 && numbers.All(n => IsAllowed(n, TradeKind.Services, false))
            ? TradeKind.Services
            : TradeKind.Goods;
    }
}

/// <summary>
/// Credit (revenue) accounts a sales invoice line may use (owner decisions 2026-12-09): goods sell on 5111/5112,
/// services on 5113, and 5118 (other revenue) fits both. 5114 and 5117 are left out. Matched by number prefix.
/// </summary>
public static class SalesCreditAccounts
{
    private static readonly string[] Goods = ["5111", "5112", "5118"];

    private static readonly string[] Services = ["5113", "5118"];

    public static bool IsAllowed(string accountNumber, TradeKind kind)
    {
        // TT99 has a single revenue account 511 without sub-accounts: it serves both kinds.
        if (accountNumber == "511")
        {
            return true;
        }

        var roots = kind == TradeKind.Services ? Services : Goods;
        return roots.Any(r => accountNumber.StartsWith(r, StringComparison.Ordinal));
    }

    /// <summary>The kind of an invoice saved before the kind existed: services when every line is 5113, goods otherwise.</summary>
    public static TradeKind Infer(IEnumerable<string> creditAccountNumbers)
    {
        var numbers = creditAccountNumbers.ToList();
        return numbers.Count > 0 && numbers.All(n => n.StartsWith("5113", StringComparison.Ordinal)) ? TradeKind.Services : TradeKind.Goods;
    }
}
