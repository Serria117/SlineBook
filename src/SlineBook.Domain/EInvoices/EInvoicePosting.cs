using SlineBook.Domain.Common;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Domain.EInvoices;

/// <summary>An invoice line as it will be recorded: whole dong, discounts already taken off.</summary>
public sealed record EInvoicePostingLine(int LineNo, decimal Amount, decimal DiscountAmount, string? VatRateText);

/// <summary>One VAT line of one voucher.</summary>
public sealed record EInvoiceVatShare(int Group, VatCategory Category, decimal Percent, decimal GoodsAmount, decimal VatAmount, bool IsManual);

/// <summary>
/// Turns the printed invoice into the figures of vouchers (ADR-057). The invoice's own amounts are kept: nothing is
/// recomputed from quantity × price, and rounding differences go to the largest line.
/// </summary>
public static class EInvoicePosting
{
    private const EInvoiceIssues Blocking = EInvoiceIssues.TotalsMismatch | EInvoiceIssues.RelatedInvoice | EInvoiceIssues.Replaced
        | EInvoiceIssues.ForeignCurrency | EInvoiceIssues.HasFees | EInvoiceIssues.UnknownVatRate
        | EInvoiceIssues.Canceled | EInvoiceIssues.MissingDetail;

    /// <summary>Such invoices are entered by hand for now (D10, D12).</summary>
    public static bool CanGenerate(EInvoiceIssues issues) => (issues & Blocking) == 0;

    /// <summary>A replacement can be generated like any invoice once what it replaces has been dealt with (ADR-061).</summary>
    public static bool CanGenerate(EInvoice invoice, bool asReplacement) => CanGenerate(
        asReplacement && invoice.Relation == EInvoiceRelation.Replacement ? invoice.Issues & ~EInvoiceIssues.RelatedInvoice : invoice.Issues);

    /// <summary>An adjustment or replacement with nothing else wrong is handled by the correction screen (ADR-061).</summary>
    public static bool CanCorrect(EInvoiceRelation relation, EInvoiceIssues issues) =>
        relation != EInvoiceRelation.None && CanGenerate(issues & ~EInvoiceIssues.RelatedInvoice);

    public static IReadOnlyList<EInvoicePostingLine> Lines(IReadOnlyList<EInvoiceLine> lines, IReadOnlyList<EInvoiceTax> taxes, decimal totalBeforeTax)
    {
        var ordered = lines.OrderBy(l => l.LineNo).ToList();
        var soleRate = taxes.Select(t => t.VatRateText).Distinct().ToList() is { Count: 1 } one ? one[0] : null;
        string? RateOf(EInvoiceLine l) => string.IsNullOrWhiteSpace(l.VatRateText) ? soleRate : l.VatRateText;

        // Promotions and zero lines are left out (D8): a voucher line must carry money.
        var result = ordered
            .Where(l => l.Nature is not (EInvoiceLineNature.Note or EInvoiceLineNature.CommercialDiscount) && l.Amount > 0m)
            .Select(l => new EInvoicePostingLine(l.LineNo, Round(l.Amount), Round(l.DiscountAmount), RateOf(l)))
            .ToList();

        // A separate discount line comes off the nearest earlier line of the same rate that can carry it.
        foreach (var discount in ordered.Where(l => l.Nature == EInvoiceLineNature.CommercialDiscount && l.Amount != 0m))
        {
            var left = Round(Math.Abs(discount.Amount));
            var rate = RateOf(discount);
            var targets = result
                .Select((line, index) => (line, index))
                .OrderByDescending(x => x.line.VatRateText == rate)
                .ThenByDescending(x => x.line.LineNo < discount.LineNo)
                .ThenByDescending(x => x.line.LineNo < discount.LineNo ? x.line.LineNo : -x.line.LineNo)
                .Select(x => x.index)
                .ToList();
            foreach (var index in targets)
            {
                if (left == 0m)
                {
                    break;
                }

                var take = Math.Min(left, result[index].Amount - 1m);
                if (take <= 0m)
                {
                    continue;
                }

                result[index] = result[index] with { Amount = result[index].Amount - take, DiscountAmount = result[index].DiscountAmount + take };
                left -= take;
            }

            if (left > 0m)
            {
                throw new DomainException("einvoice.discount_too_large", "Chiết khấu lớn hơn tiền hàng, hãy nhập tay hóa đơn này.");
            }
        }

        if (result.Count == 0)
        {
            throw new DomainException("einvoice.no_amount", "Hóa đơn không có dòng nào có tiền.");
        }

        var rounding = Round(totalBeforeTax) - result.Sum(l => l.Amount);
        if (rounding != 0m)
        {
            var largest = result.IndexOf(result.MaxBy(l => l.Amount)!);
            result[largest] = result[largest] with { Amount = result[largest].Amount + rounding };
        }

        return result;
    }

    /// <summary>
    /// VAT lines of every voucher. <paramref name="lines"/> pairs each posting amount with the voucher (group) it
    /// goes to; the tax of the invoice is shared in proportion and adds up to the invoice's total tax.
    /// </summary>
    public static IReadOnlyList<EInvoiceVatShare> Vat(
        IReadOnlyList<(int Group, decimal Amount, string? VatRateText)> lines, IReadOnlyList<EInvoiceTax> taxes, decimal totalTax)
    {
        // A sales invoice without VAT (template 2) has no rate anywhere.
        if (taxes.Count == 0 && lines.All(l => string.IsNullOrWhiteSpace(l.VatRateText)) && totalTax == 0m)
        {
            return [];
        }

        var parsed = lines.Select(l => VatRateText.TryParse(l.VatRateText, out var category, out var percent)
            ? (l.Group, l.Amount, Category: category, Percent: percent)
            : throw new DomainException("einvoice.line_without_rate", "Có dòng không xác định được thuế suất, hãy nhập tay hóa đơn này.")).ToList();

        var shares = parsed
            .GroupBy(l => (l.Group, l.Category, l.Percent))
            .Select(g => new EInvoiceVatShare(g.Key.Group, g.Key.Category, g.Key.Percent, g.Sum(l => l.Amount), 0m, false))
            .OrderBy(s => s.Group).ThenBy(s => s.Category).ThenBy(s => s.Percent)
            .ToList();

        foreach (var rate in shares.Where(s => s.Category == VatCategory.Rate && s.Percent > 0m).GroupBy(s => s.Percent).ToList())
        {
            var printed = taxes
                .Where(t => VatRateText.TryParse(t.VatRateText, out var c, out var p) && c == VatCategory.Rate && p == rate.Key)
                .ToList();
            var goods = rate.Sum(s => s.GoodsAmount);
            var tax = printed.Count > 0 ? Round(printed.Sum(t => t.TaxAmount)) : MoneyRounding.PercentOf(goods, rate.Key, 0);
            var left = tax;
            var members = rate.OrderBy(s => s.GoodsAmount).ToList();
            for (var i = 0; i < members.Count; i++)
            {
                var part = i == members.Count - 1 ? left : Round(tax * members[i].GoodsAmount / goods);
                left -= part;
                shares[shares.IndexOf(members[i])] = members[i] with { VatAmount = part };
            }
        }

        var difference = Round(totalTax) - shares.Sum(s => s.VatAmount);
        if (difference != 0m)
        {
            var largest = shares.Where(s => s.VatAmount > 0m).MaxBy(s => s.VatAmount)
                ?? throw new DomainException("einvoice.tax_mismatch", "Tiền thuế trên hóa đơn không khớp thuế suất, hãy nhập tay.");
            shares[shares.IndexOf(largest)] = largest with { VatAmount = largest.VatAmount + difference };
        }

        return shares
            .Select(s => s with { IsManual = s.Category == VatCategory.Rate && s.VatAmount != MoneyRounding.PercentOf(s.GoodsAmount, s.Percent, 0) })
            .ToList();
    }

    private static decimal Round(decimal value) => Math.Round(value, 0, MidpointRounding.AwayFromZero);
}

/// <summary>How alike two item names are, for suggestions only; never enough to match by itself.</summary>
public static class ItemNameSimilarity
{
    /// <summary>Shared words over all words, 0 when the numbers in the names (sizes, volumes) differ.</summary>
    public static double Score(string first, string second)
    {
        var a = Words(first);
        var b = Words(second);
        if (a.Count == 0 || b.Count == 0 || !Numbers(a).SetEquals(Numbers(b)))
        {
            return 0d;
        }

        var shared = a.Count(b.Contains);
        return (double)shared / (a.Count + b.Count - shared);
    }

    /// <summary>True when two names of the same item code share almost no words (codes inside names do not count).</summary>
    public static bool LooksDifferent(string first, string second)
    {
        var a = Words(first).Where(t => !t.Any(char.IsDigit)).ToHashSet();
        var b = Words(second).Where(t => !t.Any(char.IsDigit)).ToHashSet();
        if (a.Count == 0 || b.Count == 0)
        {
            return false;
        }

        var shared = a.Count(b.Contains);
        return (double)shared / (a.Count + b.Count - shared) < 0.3d;
    }

    private static HashSet<string> Words(string name) =>
        SearchText.Terms(new string(name.Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray())).ToHashSet();

    private static HashSet<string> Numbers(IEnumerable<string> terms) => terms.Where(t => t.Any(char.IsDigit)).ToHashSet();
}
