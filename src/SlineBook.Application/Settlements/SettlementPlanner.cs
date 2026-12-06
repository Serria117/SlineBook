namespace SlineBook.Application.Settlements;

/// <summary>An entry that still has an open amount, as the planner sees it.</summary>
public sealed record OpenItem(Guid EntryId, DateOnly Date, int Seq, decimal Remaining);

/// <summary>One piece of a settlement: <see cref="Amount"/> of an increase entry paid by a decrease entry.</summary>
public sealed record SettleAllocation(Guid IncreaseEntryId, Guid DecreaseEntryId, decimal Amount);

/// <summary>Pure matching of debts against payments, so it can be tested without a database.</summary>
public static class SettlementPlanner
{
    /// <summary>First in, first out: oldest debts are paid first by the oldest payments, until either side runs out.</summary>
    public static IReadOnlyList<SettleAllocation> Fifo(IEnumerable<OpenItem> increases, IEnumerable<OpenItem> decreases) =>
        Match(
            increases.OrderBy(i => i.Date).ThenBy(i => i.Seq).Select(i => (i.EntryId, i.Remaining)).ToList(),
            decreases.OrderBy(d => d.Date).ThenBy(d => d.Seq).ToList());

    /// <summary>
    /// Pays the wanted amount of each increase entry (in the order given) from the decrease entries (oldest first).
    /// An amount that cannot be covered is cut to what the payments can cover.
    /// </summary>
    public static IReadOnlyList<SettleAllocation> Match(IReadOnlyList<(Guid EntryId, decimal Wanted)> wanted, IReadOnlyList<OpenItem> decreases)
    {
        var left = decreases.Select(d => (d.EntryId, Remaining: d.Remaining)).ToList();
        var result = new List<SettleAllocation>();
        var cursor = 0;
        foreach (var (entryId, amount) in wanted)
        {
            var need = amount;
            while (need > 0m && cursor < left.Count)
            {
                var available = left[cursor].Remaining;
                if (available <= 0m)
                {
                    cursor++;
                    continue;
                }

                var take = Math.Min(need, available);
                result.Add(new SettleAllocation(entryId, left[cursor].EntryId, take));
                left[cursor] = (left[cursor].EntryId, available - take);
                need -= take;
            }
        }

        return result;
    }
}
