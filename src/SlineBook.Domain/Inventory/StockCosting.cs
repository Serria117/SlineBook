namespace SlineBook.Domain.Inventory;

/// <summary>
/// One movement as the costing sees it, all of one item in one warehouse. <paramref name="SourceId"/> is set on goods a
/// customer returns: the id of the issue that sold them. <paramref name="AllowanceQuantity"/> is set on a purchase
/// allowance, a value-only movement (no quantity) whose <paramref name="ReturnValue"/> is what the supplier takes off.
/// </summary>
public sealed record CostingMove(
    Guid Id, DateOnly Date, bool IsReceipt, decimal Quantity, decimal Amount, long Sequence, bool KeepCost = false, decimal? ReturnValue = null,
    Guid? SourceId = null, decimal? AllowanceQuantity = null);

/// <summary>
/// Cost of issues in whole VND. Movements of one day are taken receipts first, then in posting order.
/// An issue that empties the stock takes the whole remaining value, so no rounding remainder stays behind.
/// A return of purchased goods (<see cref="CostingMove.ReturnValue"/>) leaves at the price of the original invoice.
/// Goods a customer returns (<see cref="CostingMove.SourceId"/>) come back at the cost they were sold at.
/// A purchase allowance (<see cref="CostingMove.AllowanceQuantity"/>) takes value out of stock for the units still on hand.
/// </summary>
public static class StockCosting
{
    /// <summary>
    /// The order movements are processed in. Goods returned on the day they were sold are taken with the issues, in posting
    /// order, so they always come after their sale.
    /// </summary>
    public static IEnumerable<CostingMove> InOrder(IEnumerable<CostingMove> moves)
    {
        var all = moves.ToList();
        var issueDates = all.Where(m => !m.IsReceipt).ToDictionary(m => m.Id, m => m.Date);
        return all.OrderBy(m => m.Date)
            .ThenBy(m => !m.IsReceipt || (m.SourceId is { } source && issueDates.TryGetValue(source, out var sold) && sold == m.Date))
            .ThenBy(m => m.Sequence);
    }

    /// <summary>
    /// Value of goods a customer returns: the share of the sale's <paramref name="cost"/> that brings all returns of that
    /// sale up to their share of its quantity, so returning everything, in any number of steps, gives back exactly the cost.
    /// </summary>
    public static decimal CustomerReturnValue(decimal cost, decimal sold, decimal returnedBefore, decimal valueBefore, decimal returned) =>
        Math.Max(Math.Round(cost * (returnedBefore + returned) / sold, 0, MidpointRounding.AwayFromZero) - valueBefore, 0m);

    /// <summary>
    /// The part of a purchase allowance that comes off stock value: the share of the units it is for
    /// (<paramref name="allowanceQuantity"/>) that is still on hand, never more than the stock is worth. The rest belongs to
    /// goods already sold.
    /// </summary>
    public static decimal AllowanceCost(decimal value, decimal allowanceQuantity, decimal onHand, decimal stockValue)
    {
        if (allowanceQuantity <= 0m || onHand <= 0m)
        {
            return 0m;
        }

        var cost = Math.Round(value * Math.Min(onHand, allowanceQuantity) / allowanceQuantity, 0, MidpointRounding.AwayFromZero);
        return Math.Clamp(cost, 0m, Math.Max(stockValue, 0m));
    }

    /// <summary>
    /// Moving average (bình quân tức thời). Returns the cost of every issue (and of every purchase allowance, taken at its
    /// place among the issues) and the value of every customer return. Movements
    /// with <see cref="CostingMove.KeepCost"/> (locked period) keep their amount. With too little stock the last known unit
    /// cost is used.
    /// </summary>
    public static IReadOnlyDictionary<Guid, decimal> MovingAverage(decimal openingQuantity, decimal openingAmount, IEnumerable<CostingMove> moves)
    {
        var quantity = openingQuantity;
        var amount = openingAmount;
        var unit = quantity > 0m ? amount / quantity : 0m;
        var costs = new Dictionary<Guid, decimal>();
        var sales = new CustomerReturns();
        foreach (var move in InOrder(moves))
        {
            if (move.IsReceipt)
            {
                var value = move.Amount;
                if (move.SourceId is not null)
                {
                    value = sales.Take(move);
                    costs[move.Id] = value;
                }

                // A receipt that arrives after the goods were already issued starts the average again.
                unit = quantity + move.Quantity > 0m && quantity >= 0m
                    ? (amount + value) / (quantity + move.Quantity)
                    : value / move.Quantity;
                quantity += move.Quantity;
                amount += value;
                continue;
            }

            var cost = move.KeepCost ? move.Amount
                : move.AllowanceQuantity is { } allowance ? AllowanceCost(move.ReturnValue!.Value, allowance, quantity, amount)
                : move.ReturnValue is { } returned ? ReturnCost(move.Quantity, quantity, amount, returned)
                : Cost(move.Quantity, quantity, amount, unit);
            costs[move.Id] = cost;
            if (move.AllowanceQuantity is null)
            {
                sales.Sold(move.Id, move.Quantity, cost);
            }

            quantity -= move.Quantity;
            amount -= cost;

            // A return or an allowance leaves at its own price, so what remains has a new unit cost (never a negative one).
            if (move.ReturnValue is not null && quantity > 0m && amount >= 0m)
            {
                unit = amount / quantity;
            }
        }

        return costs;
    }

    /// <summary>
    /// Period-end average (bình quân cuối kỳ): every issue of the period is priced at (opening value + receipts) /
    /// (opening quantity + receipts). Purchase returns of the period are taken out first, at their own price, then purchase
    /// allowances for what is available to the period at that point, so the average includes them. Customer
    /// returns of earlier sales count as receipts; those of sales inside the period stay out of the average, as giving goods
    /// back at the average does not change it. <paramref name="earlierMoves"/> (before the period) only tell what the earlier
    /// sales cost and what was already returned of them.
    /// </summary>
    public static IReadOnlyDictionary<Guid, decimal> PeriodAverage(
        decimal openingQuantity, decimal openingAmount, IReadOnlyList<CostingMove> periodMoves, IReadOnlyList<CostingMove>? earlierMoves = null)
    {
        var sales = new CustomerReturns();
        foreach (var move in earlierMoves ?? [])
        {
            if (!move.IsReceipt && move.AllowanceQuantity is null)
            {
                sales.Sold(move.Id, move.Quantity, move.Amount);
            }
            else if (move.SourceId is { } source)
            {
                sales.Returned(source, move.Quantity, move.Amount);
            }
        }

        var ordered = InOrder(periodMoves).ToList();
        var soldInPeriod = ordered.Where(m => !m.IsReceipt).Select(m => m.Id).ToHashSet();
        bool ReturnsSaleOfPeriod(CostingMove m) => m.IsReceipt && m.SourceId is { } source && soldInPeriod.Contains(source);

        var costs = new Dictionary<Guid, decimal>();
        var quantity = openingQuantity;
        var amount = openingAmount;
        foreach (var move in ordered.Where(m => m.IsReceipt && !ReturnsSaleOfPeriod(m)))
        {
            var value = move.Amount;
            if (move.SourceId is not null)
            {
                value = sales.Take(move);
                costs[move.Id] = value;
            }

            quantity += move.Quantity;
            amount += value;
        }

        var unit = quantity > 0m ? amount / quantity : 0m;
        foreach (var move in ordered.Where(m => !m.IsReceipt && m.ReturnValue is not null && m.AllowanceQuantity is null))
        {
            var cost = ReturnCost(move.Quantity, quantity, amount, move.ReturnValue!.Value);
            costs[move.Id] = cost;
            quantity -= move.Quantity;
            amount -= cost;
        }

        foreach (var move in ordered.Where(m => m.AllowanceQuantity is not null))
        {
            var cost = move.KeepCost ? move.Amount : AllowanceCost(move.ReturnValue!.Value, move.AllowanceQuantity!.Value, quantity, amount);
            costs[move.Id] = cost;
            amount -= cost;
        }

        if (quantity > 0m && amount >= 0m)
        {
            unit = amount / quantity;
        }

        foreach (var move in ordered.Where(m => m.IsReceipt ? ReturnsSaleOfPeriod(m) : m.ReturnValue is null))
        {
            if (move.IsReceipt)
            {
                var value = sales.Take(move);
                costs[move.Id] = value;
                quantity += move.Quantity;
                amount += value;
                continue;
            }

            var cost = Cost(move.Quantity, quantity, amount, unit);
            costs[move.Id] = cost;
            sales.Sold(move.Id, move.Quantity, cost);
            quantity -= move.Quantity;
            amount -= cost;
        }

        return costs;
    }

    /// <summary>Lowest quantity on hand from <paramref name="from"/> onwards (negative means more was issued than there was).</summary>
    public static decimal LowestQuantity(decimal openingQuantity, IEnumerable<CostingMove> moves, DateOnly from)
    {
        var quantity = openingQuantity;
        decimal? lowest = null;
        foreach (var move in InOrder(moves))
        {
            quantity += move.IsReceipt ? move.Quantity : -move.Quantity;
            if (move.Date >= from && (lowest is null || quantity < lowest))
            {
                lowest = quantity;
            }
        }

        return lowest ?? quantity;
    }

    /// <summary>
    /// Value a return takes from stock: its price on the original invoice, but never so that stock is left with a
    /// negative value, or with a value and no goods.
    /// </summary>
    private static decimal ReturnCost(decimal returned, decimal onHand, decimal value, decimal price)
    {
        var left = onHand - returned;
        if (left > 0m)
        {
            return Math.Min(price, Math.Max(value, 0m));
        }

        return left == 0m && value >= 0m ? value : price;
    }

    private static decimal Cost(decimal issued, decimal onHand, decimal value, decimal unit) =>
        issued == onHand && value >= 0m
            ? value
            : Math.Round(issued * unit, 0, MidpointRounding.AwayFromZero);

    /// <summary>What each sale cost and how much of it has come back, to value customer returns in processing order.</summary>
    private sealed class CustomerReturns
    {
        private readonly Dictionary<Guid, (decimal Quantity, decimal Cost)> _sales = [];
        private readonly Dictionary<Guid, (decimal Quantity, decimal Value)> _returned = [];

        public void Sold(Guid issueId, decimal quantity, decimal cost) => _sales[issueId] = (quantity, cost);

        public void Returned(Guid issueId, decimal quantity, decimal value)
        {
            var (before, valueBefore) = _returned.GetValueOrDefault(issueId);
            _returned[issueId] = (before + quantity, valueBefore + value);
        }

        /// <summary>The value of one return; its own amount when it keeps it or when its sale is not known.</summary>
        public decimal Take(CostingMove move)
        {
            var source = move.SourceId!.Value;
            var value = move.Amount;
            if (!move.KeepCost && _sales.TryGetValue(source, out var sale))
            {
                var (before, valueBefore) = _returned.GetValueOrDefault(source);
                value = CustomerReturnValue(sale.Cost, sale.Quantity, before, valueBefore, move.Quantity);
            }

            Returned(source, move.Quantity, value);
            return value;
        }
    }
}
