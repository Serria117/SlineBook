namespace SlineBook.Domain.Inventory;

/// <summary>One movement as the costing sees it, all of one item in one warehouse.</summary>
public sealed record CostingMove(
    Guid Id, DateOnly Date, bool IsReceipt, decimal Quantity, decimal Amount, long Sequence, bool KeepCost = false, decimal? ReturnValue = null);

/// <summary>
/// Cost of issues in whole VND. Movements of one day are taken receipts first, then in posting order.
/// An issue that empties the stock takes the whole remaining value, so no rounding remainder stays behind.
/// A return of purchased goods (<see cref="CostingMove.ReturnValue"/>) leaves at the price of the original invoice.
/// </summary>
public static class StockCosting
{
    public static IEnumerable<CostingMove> InOrder(IEnumerable<CostingMove> moves) =>
        moves.OrderBy(m => m.Date).ThenByDescending(m => m.IsReceipt).ThenBy(m => m.Sequence);

    /// <summary>
    /// Moving average (bình quân tức thời). Returns the cost of every issue. Issues with <see cref="CostingMove.KeepCost"/>
    /// (locked period) keep their amount. With too little stock the last known unit cost is used.
    /// </summary>
    public static IReadOnlyDictionary<Guid, decimal> MovingAverage(decimal openingQuantity, decimal openingAmount, IEnumerable<CostingMove> moves)
    {
        var quantity = openingQuantity;
        var amount = openingAmount;
        var unit = quantity > 0m ? amount / quantity : 0m;
        var costs = new Dictionary<Guid, decimal>();
        foreach (var move in InOrder(moves))
        {
            if (move.IsReceipt)
            {
                // A receipt that arrives after the goods were already issued starts the average again.
                unit = quantity + move.Quantity > 0m && quantity >= 0m
                    ? (amount + move.Amount) / (quantity + move.Quantity)
                    : move.Amount / move.Quantity;
                quantity += move.Quantity;
                amount += move.Amount;
                continue;
            }

            var cost = move.KeepCost ? move.Amount
                : move.ReturnValue is { } returned ? ReturnCost(move.Quantity, quantity, amount, returned)
                : Cost(move.Quantity, quantity, amount, unit);
            costs[move.Id] = cost;
            quantity -= move.Quantity;
            amount -= cost;

            // A return leaves at its own price, so what remains has a new unit cost (never a negative one).
            if (move.ReturnValue is not null && quantity > 0m && amount >= 0m)
            {
                unit = amount / quantity;
            }
        }

        return costs;
    }

    /// <summary>
    /// Period-end average (bình quân cuối kỳ): every issue of the period is priced at (opening value + receipts) /
    /// (opening quantity + receipts). Returns of the period are taken out first, at their own price.
    /// </summary>
    public static IReadOnlyDictionary<Guid, decimal> PeriodAverage(decimal openingQuantity, decimal openingAmount, IReadOnlyList<CostingMove> periodMoves)
    {
        var inQuantity = openingQuantity + periodMoves.Where(m => m.IsReceipt).Sum(m => m.Quantity);
        var inAmount = openingAmount + periodMoves.Where(m => m.IsReceipt).Sum(m => m.Amount);
        var unit = inQuantity > 0m ? inAmount / inQuantity : 0m;
        var quantity = inQuantity;
        var amount = inAmount;
        var costs = new Dictionary<Guid, decimal>();
        foreach (var move in InOrder(periodMoves).Where(m => !m.IsReceipt && m.ReturnValue is not null))
        {
            var cost = ReturnCost(move.Quantity, quantity, amount, move.ReturnValue!.Value);
            costs[move.Id] = cost;
            quantity -= move.Quantity;
            amount -= cost;
        }

        if (quantity > 0m && amount >= 0m)
        {
            unit = amount / quantity;
        }

        foreach (var move in InOrder(periodMoves).Where(m => !m.IsReceipt && m.ReturnValue is null))
        {
            var cost = Cost(move.Quantity, quantity, amount, unit);
            costs[move.Id] = cost;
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
}
