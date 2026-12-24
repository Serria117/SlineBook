namespace SlineBook.Domain.Inventory;

/// <summary>
/// One movement as the costing sees it, all of one item. <paramref name="SourceId"/> is set on goods a
/// customer returns: the id of the issue that sold them. <paramref name="AllowanceQuantity"/> is set on a purchase
/// allowance, a value-only movement (no quantity) whose <paramref name="ReturnValue"/> is what the supplier takes off.
/// Both sides of a warehouse transfer have <paramref name="IsTransfer"/> set; its receipt also has
/// <paramref name="TransferId"/>, the id of the issue at the source warehouse.
/// </summary>
public sealed record CostingMove(
    Guid Id, DateOnly Date, bool IsReceipt, decimal Quantity, decimal Amount, long Sequence, bool KeepCost = false, decimal? ReturnValue = null,
    Guid? SourceId = null, decimal? AllowanceQuantity = null, Guid WarehouseId = default, Guid? TransferId = null, bool IsTransfer = false);

/// <summary>One warehouse of an item as the period-end average sees it; see <see cref="StockCosting.PeriodAverage"/>.</summary>
public sealed record PeriodStock(
    decimal OpeningQuantity, decimal OpeningAmount, IReadOnlyList<CostingMove> PeriodMoves, IReadOnlyList<CostingMove>? EarlierMoves = null);

/// <summary>
/// Cost of issues in whole VND. Movements of one day are taken receipts first, then warehouse transfers, then the rest,
/// each in posting order. Goods moved to another warehouse arrive there at what they cost the source.
/// An issue that empties the stock takes the whole remaining value, so no rounding remainder stays behind.
/// A return of purchased goods (<see cref="CostingMove.ReturnValue"/>) leaves at the price of the original invoice.
/// Goods a customer returns (<see cref="CostingMove.SourceId"/>) come back at the cost they were sold at.
/// A purchase allowance (<see cref="CostingMove.AllowanceQuantity"/>) takes value out of stock for the units still on hand.
/// </summary>
public static class StockCosting
{
    private const int SolveRounds = 20;
    private const int PolishRounds = 50;

    /// <summary>
    /// The order movements are processed in. Inside a day: receipts, then warehouse transfers (each issue directly followed
    /// by its receipt), then issues. Goods returned on the day they were sold are taken with the issues, in posting
    /// order, so they always come after their sale.
    /// </summary>
    public static IEnumerable<CostingMove> InOrder(IEnumerable<CostingMove> moves)
    {
        var all = moves.ToList();
        var issueDates = all.Where(m => !m.IsReceipt).ToDictionary(m => m.Id, m => m.Date);
        int Stage(CostingMove m) =>
            m.IsTransfer ? 1
            : !m.IsReceipt || (m.SourceId is { } source && issueDates.TryGetValue(source, out var sold) && sold == m.Date) ? 2
            : 0;
        return all.OrderBy(m => m.Date).ThenBy(Stage).ThenBy(m => m.Sequence);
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
    /// Moving average (bình quân tức thời) of one warehouse. Returns the cost of every issue (and of every purchase
    /// allowance, taken at its place among the issues) and the value of every customer return and transfer receipt.
    /// Movements with <see cref="CostingMove.KeepCost"/> (locked period) keep their amount. With too little stock the last
    /// known unit cost is used.
    /// </summary>
    public static IReadOnlyDictionary<Guid, decimal> MovingAverage(decimal openingQuantity, decimal openingAmount, IEnumerable<CostingMove> moves) =>
        MovingAverage(
            new Dictionary<Guid, (decimal Quantity, decimal Amount)> { [Guid.Empty] = (openingQuantity, openingAmount) },
            moves.Select(m => m with { WarehouseId = Guid.Empty }));

    /// <summary>
    /// Moving average of one item over several warehouses, each with its own average, processed in one common order so goods
    /// moved between them arrive at the cost they left with. A transfer receipt whose issue is not among the moves keeps its
    /// own amount. A warehouse without an entry in <paramref name="openings"/> starts empty.
    /// </summary>
    public static IReadOnlyDictionary<Guid, decimal> MovingAverage(
        IReadOnlyDictionary<Guid, (decimal Quantity, decimal Amount)> openings, IEnumerable<CostingMove> moves)
    {
        var stocks = new Dictionary<Guid, Running>();
        var costs = new Dictionary<Guid, decimal>();
        var sales = new CustomerReturns();
        foreach (var move in InOrder(moves))
        {
            if (!stocks.TryGetValue(move.WarehouseId, out var stock))
            {
                var (openingQuantity, openingAmount) = openings.GetValueOrDefault(move.WarehouseId);
                stocks[move.WarehouseId] = stock = new Running(openingQuantity, openingAmount);
            }

            if (move.IsReceipt)
            {
                var value = move.Amount;
                if (move.SourceId is not null)
                {
                    value = sales.Take(move);
                    costs[move.Id] = value;
                }
                else if (move.TransferId is { } issue)
                {
                    value = !move.KeepCost && costs.TryGetValue(issue, out var moved) ? moved : move.Amount;
                    costs[move.Id] = value;
                }

                // A receipt that arrives after the goods were already issued starts the average again.
                stock.Unit = stock.Quantity + move.Quantity > 0m && stock.Quantity >= 0m
                    ? (stock.Amount + value) / (stock.Quantity + move.Quantity)
                    : value / move.Quantity;
                stock.Quantity += move.Quantity;
                stock.Amount += value;
                continue;
            }

            var cost = move.KeepCost ? move.Amount
                : move.AllowanceQuantity is { } allowance ? AllowanceCost(move.ReturnValue!.Value, allowance, stock.Quantity, stock.Amount)
                : move.ReturnValue is { } returned ? ReturnCost(move.Quantity, stock.Quantity, stock.Amount, returned)
                : Cost(move.Quantity, stock.Quantity, stock.Amount, stock.Unit);
            costs[move.Id] = cost;
            if (move.AllowanceQuantity is null)
            {
                sales.Sold(move.Id, move.Quantity, cost);
            }

            stock.Quantity -= move.Quantity;
            stock.Amount -= cost;

            // A return or an allowance leaves at its own price, so what remains has a new unit cost (never a negative one).
            if (move.ReturnValue is not null && stock.Quantity > 0m && stock.Amount >= 0m)
            {
                stock.Unit = stock.Amount / stock.Quantity;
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
        var sales = CustomerReturns.From(earlierMoves);
        var ordered = InOrder(periodMoves).ToList();
        var soldInPeriod = ordered.Where(m => !m.IsReceipt).Select(m => m.Id).ToHashSet();
        bool ReturnsSaleOfPeriod(CostingMove m) => m.IsReceipt && m.SourceId is { } source && soldInPeriod.Contains(source);

        var costs = new Dictionary<Guid, decimal>();
        var (quantity, amount, unit) = Available(openingQuantity, openingAmount, ordered, ReturnsSaleOfPeriod, sales, costs);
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

            var cost = move is { IsTransfer: true, KeepCost: true } ? move.Amount : Cost(move.Quantity, quantity, amount, unit);
            costs[move.Id] = cost;
            sales.Sold(move.Id, move.Quantity, cost);
            quantity -= move.Quantity;
            amount -= cost;
        }

        return costs;
    }

    /// <summary>
    /// The period-end average of one item over warehouses that move goods between each other, by warehouse id. Returns
    /// the costs of all of them; a transfer receipt gets the cost of its issue. Warehouses are priced source first. Those
    /// that send goods round in a circle are solved together. A transfer whose source is not given keeps its amount.
    /// </summary>
    public static IReadOnlyDictionary<Guid, decimal> PeriodAverage(IReadOnlyDictionary<Guid, PeriodStock> warehouses)
    {
        var issueWarehouses = warehouses
            .SelectMany(w => w.Value.PeriodMoves.Where(m => !m.IsReceipt && m.IsTransfer).Select(m => (m.Id, Warehouse: w.Key)))
            .ToDictionary(x => x.Id, x => x.Warehouse);
        var transfers = warehouses
            .SelectMany(w => w.Value.PeriodMoves
                .Where(m => m.TransferId is { } issue && issueWarehouses.ContainsKey(issue) && !m.KeepCost)
                .Select(m => new Transfer(m.Id, m.TransferId!.Value, issueWarehouses[m.TransferId.Value], w.Key, m.Quantity)))
            .ToList();

        // By transfer receipt id, the value the goods arrive with.
        var values = warehouses.Values.SelectMany(w => w.PeriodMoves).Where(m => m.TransferId is not null).ToDictionary(m => m.Id, m => m.Amount);
        var costs = new Dictionary<Guid, decimal>();
        foreach (var group in ConnectedGroups(warehouses.Keys.Order().ToList(), transfers))
        {
            foreach (var transfer in transfers.Where(t => group.Contains(t.Target) && !group.Contains(t.Source)))
            {
                values[transfer.ReceiptId] = costs[transfer.IssueId];
            }

            var inside = transfers.Where(t => group.Contains(t.Source) && group.Contains(t.Target)).ToList();
            if (inside.Count == 0)
            {
                foreach (var warehouse in group)
                {
                    Price(warehouses[warehouse], values, costs);
                }

                continue;
            }

            SolveCircle(warehouses, group, inside, values);
            for (var round = 0; round < PolishRounds; round++)
            {
                var changed = false;
                foreach (var warehouse in group)
                {
                    Price(warehouses[warehouse], values, costs);
                    foreach (var transfer in inside.Where(t => t.Source == warehouse && values[t.ReceiptId] != costs[t.IssueId]))
                    {
                        values[transfer.ReceiptId] = costs[transfer.IssueId];
                        changed = true;
                    }
                }

                if (!changed)
                {
                    break;
                }
            }

            // Transfers now keep their value, so both sides are equal even when the rounds above did not settle.
            var kept = inside.ToDictionary(t => t.IssueId, t => values[t.ReceiptId]);
            foreach (var warehouse in group)
            {
                Price(warehouses[warehouse], values, costs, kept);
            }
        }

        foreach (var (receiptId, value) in values)
        {
            costs[receiptId] = value;
        }

        return costs;
    }

    /// <summary>The average of one warehouse with transfers arriving at <paramref name="values"/>, added to <paramref name="costs"/>.</summary>
    private static void Price(
        PeriodStock stock, Dictionary<Guid, decimal> values, Dictionary<Guid, decimal> costs, Dictionary<Guid, decimal>? kept = null)
    {
        var moves = stock.PeriodMoves
            .Select(m => m.TransferId is not null ? m with { Amount = values[m.Id] }
                : kept is not null && kept.TryGetValue(m.Id, out var value) ? m with { Amount = value, KeepCost = true }
                : m)
            .ToList();
        foreach (var (id, cost) in PeriodAverage(stock.OpeningQuantity, stock.OpeningAmount, moves, stock.EarlierMoves))
        {
            costs[id] = cost;
        }
    }

    /// <summary>
    /// First values of the transfers between warehouses that send goods round in a circle. With Q and A the quantity and
    /// value available to warehouse i, and c = A less what comes from inside the circle, the unit costs u solve
    /// u_i·Q_i − Σ_j T_ji·u_j = c_i, where T_ji is the quantity moved from j to i.
    /// </summary>
    private static void SolveCircle(
        IReadOnlyDictionary<Guid, PeriodStock> warehouses, List<Guid> group, List<Transfer> inside, Dictionary<Guid, decimal> values)
    {
        foreach (var transfer in inside)
        {
            values[transfer.ReceiptId] = 0m;
        }

        var size = group.Count;
        for (var round = 0; round < SolveRounds; round++)
        {
            var matrix = new decimal[size, size + 1];
            for (var i = 0; i < size; i++)
            {
                var stock = warehouses[group[i]];
                var ordered = InOrder(stock.PeriodMoves.Select(m => m.TransferId is null ? m : m with { Amount = values[m.Id] })).ToList();
                var soldInPeriod = ordered.Where(m => !m.IsReceipt).Select(m => m.Id).ToHashSet();
                var (quantity, amount, _) = Available(
                    stock.OpeningQuantity, stock.OpeningAmount, ordered,
                    m => m.IsReceipt && m.SourceId is { } source && soldInPeriod.Contains(source),
                    CustomerReturns.From(stock.EarlierMoves), []);
                if (quantity <= 0m)
                {
                    matrix[i, i] = 1m;
                    continue;
                }

                matrix[i, i] = quantity;
                matrix[i, size] = amount;
                foreach (var transfer in inside.Where(t => t.Target == group[i]))
                {
                    matrix[i, group.IndexOf(transfer.Source)] -= transfer.Quantity;
                    matrix[i, size] -= values[transfer.ReceiptId];
                }
            }

            if (Solve(matrix) is not { } units)
            {
                return;
            }

            var changed = false;
            foreach (var transfer in inside)
            {
                var value = Math.Max(Math.Round(transfer.Quantity * units[group.IndexOf(transfer.Source)], 0, MidpointRounding.AwayFromZero), 0m);
                changed |= value != values[transfer.ReceiptId];
                values[transfer.ReceiptId] = value;
            }

            if (!changed)
            {
                return;
            }
        }
    }

    /// <summary>Gaussian elimination with partial pivoting of an augmented matrix; null when it is singular.</summary>
    private static decimal[]? Solve(decimal[,] matrix)
    {
        var size = matrix.GetLength(0);
        for (var column = 0; column < size; column++)
        {
            var pivot = column;
            for (var row = column + 1; row < size; row++)
            {
                if (Math.Abs(matrix[row, column]) > Math.Abs(matrix[pivot, column]))
                {
                    pivot = row;
                }
            }

            if (matrix[pivot, column] == 0m)
            {
                return null;
            }

            for (var k = column; k <= size; k++)
            {
                (matrix[column, k], matrix[pivot, k]) = (matrix[pivot, k], matrix[column, k]);
            }

            for (var row = column + 1; row < size; row++)
            {
                var factor = matrix[row, column] / matrix[column, column];
                for (var k = column; k <= size; k++)
                {
                    matrix[row, k] -= factor * matrix[column, k];
                }
            }
        }

        var solution = new decimal[size];
        for (var row = size - 1; row >= 0; row--)
        {
            var rest = matrix[row, size];
            for (var k = row + 1; k < size; k++)
            {
                rest -= matrix[row, k] * solution[k];
            }

            solution[row] = rest / matrix[row, row];
        }

        return solution;
    }

    /// <summary>
    /// The warehouses grouped so that those sending goods round in a circle are together, each group after every group it
    /// receives goods from (Tarjan's strongly connected components).
    /// </summary>
    private static List<List<Guid>> ConnectedGroups(List<Guid> warehouses, List<Transfer> transfers)
    {
        var targets = transfers.ToLookup(t => t.Source, t => t.Target);
        var index = new Dictionary<Guid, int>();
        var low = new Dictionary<Guid, int>();
        var stack = new Stack<Guid>();
        var groups = new List<List<Guid>>();

        void Visit(Guid warehouse)
        {
            index[warehouse] = low[warehouse] = index.Count;
            stack.Push(warehouse);
            foreach (var target in targets[warehouse])
            {
                if (!index.TryGetValue(target, out var targetIndex))
                {
                    Visit(target);
                    low[warehouse] = Math.Min(low[warehouse], low[target]);
                }
                else if (stack.Contains(target))
                {
                    low[warehouse] = Math.Min(low[warehouse], targetIndex);
                }
            }

            if (low[warehouse] != index[warehouse])
            {
                return;
            }

            var group = new List<Guid>();
            do
            {
                group.Add(stack.Pop());
            }
            while (group[^1] != warehouse);
            groups.Add(group);
        }

        foreach (var warehouse in warehouses.Where(w => !index.ContainsKey(w)))
        {
            Visit(warehouse);
        }

        // A group is finished only after all it sends to, so the sources come last.
        groups.Reverse();
        return groups;
    }

    /// <summary>
    /// What is available to the period: the opening stock and its receipts, less purchase returns and allowances, with the
    /// unit cost the issues take. Adds the costs of those returns, allowances and customer returns to
    /// <paramref name="costs"/>.
    /// </summary>
    private static (decimal Quantity, decimal Amount, decimal Unit) Available(
        decimal openingQuantity, decimal openingAmount, List<CostingMove> ordered, Func<CostingMove, bool> returnsSaleOfPeriod,
        CustomerReturns sales, Dictionary<Guid, decimal> costs)
    {
        var quantity = openingQuantity;
        var amount = openingAmount;
        foreach (var move in ordered.Where(m => m.IsReceipt && !returnsSaleOfPeriod(m)))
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

        return (quantity, amount, unit);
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

    private sealed record Transfer(Guid ReceiptId, Guid IssueId, Guid Source, Guid Target, decimal Quantity);

    /// <summary>The running stock of one warehouse under the moving average.</summary>
    private sealed class Running(decimal quantity, decimal amount)
    {
        public decimal Quantity { get; set; } = quantity;

        public decimal Amount { get; set; } = amount;

        public decimal Unit { get; set; } = quantity > 0m ? amount / quantity : 0m;
    }

    /// <summary>What each sale cost and how much of it has come back, to value customer returns in processing order.</summary>
    private sealed class CustomerReturns
    {
        private readonly Dictionary<Guid, (decimal Quantity, decimal Cost)> _sales = [];
        private readonly Dictionary<Guid, (decimal Quantity, decimal Value)> _returned = [];

        /// <summary>What the movements before a period tell: what their sales cost and what was already returned.</summary>
        public static CustomerReturns From(IEnumerable<CostingMove>? earlierMoves)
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

            return sales;
        }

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
