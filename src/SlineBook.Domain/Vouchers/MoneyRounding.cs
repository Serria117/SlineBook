using SlineBook.Domain.Common;

namespace SlineBook.Domain.Vouchers;

/// <summary>
/// Rounding of money amounts. Convention: midpoints round away from zero, to the number of decimals of the
/// dataset's business profile (0 for VND by default).
/// </summary>
public static class MoneyRounding
{
    public static decimal Round(decimal amount, int decimals) =>
        Math.Round(amount, decimals, MidpointRounding.AwayFromZero);

    /// <summary>Tax = base × rate % rounded. The rate is whatever the user entered; none is built in.</summary>
    public static decimal PercentOf(decimal baseAmount, decimal ratePercent, int decimals) =>
        Round(baseAmount * ratePercent / 100m, decimals);

    /// <summary>
    /// Splits <paramref name="total"/> in proportion to <paramref name="weights"/>. Each part is rounded and the
    /// rounding difference goes to the part with the largest weight, so the parts always add up to the total.
    /// </summary>
    public static IReadOnlyList<decimal> Allocate(decimal total, IReadOnlyList<decimal> weights, int decimals)
    {
        if (weights.Count == 0 || weights.Any(w => w < 0) || weights.Sum() <= 0)
        {
            throw new DomainException("money.weights_invalid", "Tỷ trọng phân bổ phải không âm và có tổng lớn hơn 0.");
        }

        var sum = weights.Sum();
        var parts = weights.Select(w => Round(total * w / sum, decimals)).ToArray();
        var difference = Round(total, decimals) - parts.Sum();
        if (difference != 0m)
        {
            var largest = 0;
            for (var i = 1; i < weights.Count; i++)
            {
                if (weights[i] > weights[largest])
                {
                    largest = i;
                }
            }

            parts[largest] += difference;
        }

        return parts;
    }
}
