namespace SlineBook.Domain.Vouchers;

/// <summary>Balance (debit minus credit) of one posting account that takes part in the closing.</summary>
public sealed record ClosingBalance(Guid AccountId, string Number, decimal Balance);

public sealed record ClosingEntry(Guid Debit, Guid Credit, decimal Amount);

/// <param name="Entries">Entries in booking order.</param>
/// <param name="Profit">Positive is a profit moved to 4212, negative a loss.</param>
public sealed record ProfitClosingPlan(IReadOnlyList<ClosingEntry> Entries, decimal Profit);

/// <summary>Builds the period-end profit and loss closing (ADR-050). Pure: balances in, entries out.</summary>
public static class ProfitClosingBuilder
{
    /// <summary>Revenue deductions, closed into 511 first (TT200, TT99; TT133 has no 521).</summary>
    public const string DeductionRoot = "521";

    public const string SalesRoot = "511";

    public const string ResultRoot = "911";

    public const string CurrentProfitRoot = "4212";

    public const string PriorProfitRoot = "4211";

    /// <summary>Income accounts, in the order they are closed into 911.</summary>
    public static IReadOnlyList<string> IncomeRoots { get; } = ["511", "515", "711"];

    /// <summary>Cost accounts closed into 911. 62x and 611 are left to costing and stock count (D2).</summary>
    public static IReadOnlyList<string> ExpenseRoots { get; } = ["632", "635", "641", "642", "811", "821"];

    /// <param name="balances">Balances of the posting accounts under the roots above, and of 911.</param>
    /// <param name="salesAccount">Where deductions go when no 511 account has enough revenue.</param>
    /// <param name="resultAccount">911.</param>
    /// <param name="profitAccount">4212.</param>
    public static ProfitClosingPlan Build(IReadOnlyList<ClosingBalance> balances, Guid? salesAccount, Guid resultAccount, Guid profitAccount)
    {
        var entries = new List<ClosingEntry>();
        var ordered = balances.Where(b => b.Balance != 0m).OrderBy(b => b.Number, StringComparer.Ordinal).ToList();
        var sales = ordered.Where(b => Under(b, SalesRoot) && b.Balance < 0m).ToList();
        var remainingSales = sales.ToDictionary(b => b.AccountId, b => -b.Balance);
        var net = ordered.ToDictionary(b => b.AccountId, b => b.Balance);

        // Step 1: Nợ 511 / Có 521, taken from the 511 accounts that have revenue, in number order.
        foreach (var deduction in ordered.Where(b => Under(b, DeductionRoot) && b.Balance > 0m))
        {
            var left = deduction.Balance;
            foreach (var sale in sales)
            {
                var amount = Math.Min(left, remainingSales[sale.AccountId]);
                if (amount > 0m)
                {
                    Deduct(sale.AccountId, deduction.AccountId, amount);
                    remainingSales[sale.AccountId] -= amount;
                    left -= amount;
                }
            }

            if (left > 0m && salesAccount is { } fallback)
            {
                Deduct(fallback, deduction.AccountId, left);
            }
        }

        // Steps 2 to 4: every income and cost account to 911, in the direction that zeroes it.
        foreach (var root in IncomeRoots.Concat(ExpenseRoots).Append(DeductionRoot))
        {
            foreach (var account in ordered.Where(b => Under(b, root)))
            {
                Close(account.AccountId);
            }
        }

        // A 511 account that only received deductions has no balance row of its own.
        if (salesAccount is { } target)
        {
            Close(target);
        }

        // Step 5: what is left on 911, including entries booked to it by hand.
        var profit = -ordered.Sum(b => b.Balance);
        if (profit > 0m)
        {
            entries.Add(new ClosingEntry(resultAccount, profitAccount, profit));
        }
        else if (profit < 0m)
        {
            entries.Add(new ClosingEntry(profitAccount, resultAccount, -profit));
        }

        return new ProfitClosingPlan(entries, profit);

        void Deduct(Guid sale, Guid deduction, decimal amount)
        {
            entries.Add(new ClosingEntry(sale, deduction, amount));
            net[sale] = net.GetValueOrDefault(sale) + amount;
            net[deduction] -= amount;
        }

        void Close(Guid account)
        {
            var balance = net.GetValueOrDefault(account);
            if (balance > 0m)
            {
                entries.Add(new ClosingEntry(resultAccount, account, balance));
            }
            else if (balance < 0m)
            {
                entries.Add(new ClosingEntry(account, resultAccount, -balance));
            }

            net[account] = 0m;
        }
    }

    private static bool Under(ClosingBalance balance, string root) => balance.Number.StartsWith(root, StringComparison.Ordinal);
}
