namespace SlineBook.Domain.Vouchers;

/// <summary>One configurable list of accounts a voucher line may use. The names are stored, so do not rename them.</summary>
public enum AccountRuleKind
{
    PurchaseGoods = 1,
    PurchaseFixedAsset = 2,
    PurchaseServices = 3,
    SalesGoods = 4,
    SalesServices = 5,
    CashReceipt = 6,
    CashPayment = 7,
    BankCredit = 8,
    BankDebit = 9,
}

/// <summary>
/// Which accounts each voucher type may use (ADR-066): the debit of a purchase line, the revenue of a sales line, and
/// the counter account of a receipt or payment (the money side is fixed: 111, or the chosen bank account). Matched by
/// account-number prefix, so one list serves TT133, TT200 and TT99 and their detail accounts; a number the regime lacks
/// simply never shows. The defaults are the owner's decisions; a list the owner has edited replaces its default.
/// </summary>
public sealed class AccountRules(IReadOnlyDictionary<AccountRuleKind, IReadOnlyList<string>>? custom = null)
{
    private static readonly string[] Receipts =
    [
        "111", "112", "113", "121", "128", "131", "133", "136", "138", "141", "221", "222", "228", "244",
        "331", "333", "334", "336", "338", "341", "344", "411", "515", "711",
    ];

    private static readonly string[] Payments =
    [
        "111", "112", "113", "121", "128", "131", "133", "136", "138", "141", "154", "221", "222", "228", "242", "244",
        "331", "332", "333", "334", "335", "336", "338", "341", "344", "352", "353", "356", "411",
        "621", "623", "627", "635", "641", "642", "811",
    ];

    private static readonly Dictionary<AccountRuleKind, IReadOnlyList<string>> Defaults = new()
    {
        // Goods: stock, materials, tools, goods in transit and periodic purchases.
        [AccountRuleKind.PurchaseGoods] = ["151", "152", "153", "156", "611"],

        // Goods ticked as fixed-asset purchase (input VAT on 1332): fixed and investment assets, construction in progress.
        [AccountRuleKind.PurchaseFixedAsset] = ["211", "213", "215", "217", "241"],

        // Services and costs: work in progress, prepaid, production and period costs, other costs. No assets.
        [AccountRuleKind.PurchaseServices] = ["154", "242", "621", "623", "627", "641", "642", "811"],

        // 5114 and 5117 are left out; 5118 (other revenue) fits both kinds.
        [AccountRuleKind.SalesGoods] = ["5111", "5112", "5118"],
        [AccountRuleKind.SalesServices] = ["5113", "5118"],

        [AccountRuleKind.CashReceipt] = Receipts,
        [AccountRuleKind.CashPayment] = Payments,
        [AccountRuleKind.BankCredit] = Receipts,
        [AccountRuleKind.BankDebit] = Payments,
    };

    public const int PrefixMinLength = 3;
    public const int PrefixMaxLength = 10;

    public static AccountRules Default { get; } = new();

    public static IReadOnlyList<string> DefaultPrefixes(AccountRuleKind kind) => Defaults[kind];

    public static bool IsValidPrefix(string prefix) =>
        prefix.Length is >= PrefixMinLength and <= PrefixMaxLength && prefix.All(char.IsAsciiDigit);

    public IReadOnlyList<string> Prefixes(AccountRuleKind kind) =>
        custom is not null && custom.TryGetValue(kind, out var list) ? list : Defaults[kind];

    public bool IsCustomized(AccountRuleKind kind) => custom is not null && custom.ContainsKey(kind);

    public bool Allows(AccountRuleKind kind, string accountNumber)
    {
        // TT99 has a single revenue account 511 without sub-accounts: it always serves both kinds of sale.
        if (kind is AccountRuleKind.SalesGoods or AccountRuleKind.SalesServices && accountNumber == "511")
        {
            return true;
        }

        return Prefixes(kind).Any(p => accountNumber.StartsWith(p, StringComparison.Ordinal));
    }

    public bool AllowsPurchase(string accountNumber, TradeKind kind, bool isFixedAsset) => Allows(
        kind == TradeKind.Services ? AccountRuleKind.PurchaseServices
            : isFixedAsset ? AccountRuleKind.PurchaseFixedAsset
            : AccountRuleKind.PurchaseGoods,
        accountNumber);

    /// <summary>
    /// Whether the debit accounts of a goods purchase say it bought fixed assets: at least one is only on the
    /// fixed-asset list. The choice is not stored on the voucher, and without deductible tax there is no 1332 to tell it.
    /// </summary>
    public bool IsFixedAssetPurchase(IEnumerable<string> debitAccounts) => debitAccounts.Any(n =>
        Allows(AccountRuleKind.PurchaseFixedAsset, n) && !Allows(AccountRuleKind.PurchaseGoods, n));

    public bool AllowsSale(string accountNumber, TradeKind kind) =>
        Allows(kind == TradeKind.Services ? AccountRuleKind.SalesServices : AccountRuleKind.SalesGoods, accountNumber);

    /// <summary>The list for a receipt or payment voucher; null for every other voucher type.</summary>
    public static AccountRuleKind? ForMoneyVoucher(VoucherType type) => type switch
    {
        VoucherType.CashReceipt => AccountRuleKind.CashReceipt,
        VoucherType.CashPayment => AccountRuleKind.CashPayment,
        VoucherType.BankCredit => AccountRuleKind.BankCredit,
        VoucherType.BankDebit => AccountRuleKind.BankDebit,
        _ => null,
    };

    /// <summary>
    /// The kind of a purchase saved before the kind existed: services when every line is a services account,
    /// goods otherwise (owner decision 2026-12-09). Uses the default lists: it reads history, not today's settings.
    /// </summary>
    public static TradeKind InferPurchaseKind(IEnumerable<string> debitAccountNumbers)
    {
        var numbers = debitAccountNumbers.ToList();
        return numbers.Count > 0 && numbers.All(n => Default.Allows(AccountRuleKind.PurchaseServices, n))
            ? TradeKind.Services
            : TradeKind.Goods;
    }

    /// <summary>The kind of a sale saved before the kind existed: services when every line is 5113, goods otherwise.</summary>
    public static TradeKind InferSalesKind(IEnumerable<string> creditAccountNumbers)
    {
        var numbers = creditAccountNumbers.ToList();
        return numbers.Count > 0 && numbers.All(n => n.StartsWith("5113", StringComparison.Ordinal)) ? TradeKind.Services : TradeKind.Goods;
    }
}
