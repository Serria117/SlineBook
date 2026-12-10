using SlineBook.Domain.Common;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Domain.EInvoices;

/// <summary>One signed line of a correcting invoice: negative takes away from the original, positive adds to it.</summary>
public sealed record EInvoiceSignedLine(int LineNo, string Name, decimal Amount, string? VatRateText);

/// <summary>What one correction voucher records; every amount is positive.</summary>
public sealed record EInvoiceCorrectionPart(IReadOnlyList<EInvoiceSignedLine> Lines, IReadOnlyList<EInvoiceVatShare> Vat)
{
    public decimal Goods => Lines.Sum(l => l.Amount);

    public decimal Tax => Vat.Sum(v => v.VatAmount);
}

/// <summary>
/// Splits an adjustment (or the difference a replacement makes) into what goes down and what goes up (ADR-061).
/// Vouchers carry no negative amounts, so each side becomes its own voucher.
/// </summary>
public static class EInvoiceCorrectionPosting
{
    public static (EInvoiceCorrectionPart Decrease, EInvoiceCorrectionPart Increase) Split(
        IReadOnlyList<EInvoiceSignedLine> lines, IReadOnlyList<(string? VatRateText, decimal TaxAmount)> taxes)
    {
        var rounded = lines
            .Select(l => l with { Amount = Math.Round(l.Amount, 0, MidpointRounding.AwayFromZero) })
            .Where(l => l.Amount != 0m)
            .OrderBy(l => l.LineNo)
            .ToList();
        var soleRate = taxes.Select(t => t.VatRateText).Distinct().ToList() is { Count: 1 } one ? one[0] : null;
        var rated = rounded.Select(l => string.IsNullOrWhiteSpace(l.VatRateText) ? l with { VatRateText = soleRate } : l).ToList();

        static (VatCategory Category, decimal Percent) RateOf(string? text) => VatRateText.TryParse(text, out var category, out var percent)
            ? (category, percent)
            : throw new DomainException("einvoice.line_without_rate", "Có dòng không xác định được thuế suất, hãy nhập tay hóa đơn này.");

        // A sales invoice without VAT (template 2) has no rate anywhere.
        var untaxed = taxes.Count == 0 && rated.All(l => string.IsNullOrWhiteSpace(l.VatRateText));
        var down = new List<EInvoiceVatShare>();
        var up = new List<EInvoiceVatShare>();
        if (!untaxed)
        {
            var printed = taxes
                .GroupBy(t => RateOf(t.VatRateText))
                .ToDictionary(g => g.Key, g => Math.Round(g.Sum(t => t.TaxAmount), 0, MidpointRounding.AwayFromZero));
            var rates = rated.Select(l => RateOf(l.VatRateText)).Concat(printed.Keys).Distinct().ToList();
            foreach (var rate in rates.OrderBy(r => r.Category).ThenBy(r => r.Percent))
            {
                var members = rated.Where(l => RateOf(l.VatRateText) == rate).ToList();
                var less = -members.Where(l => l.Amount < 0m).Sum(l => l.Amount);
                var more = members.Where(l => l.Amount > 0m).Sum(l => l.Amount);
                var taxed = rate.Category == VatCategory.Rate && rate.Percent > 0m;
                var tax = printed.TryGetValue(rate, out var value) ? value : taxed ? MoneyRounding.PercentOf(more, rate.Percent, 0) - MoneyRounding.PercentOf(less, rate.Percent, 0) : 0m;
                var lessTax = taxed ? MoneyRounding.PercentOf(less, rate.Percent, 0) : 0m;
                var moreTax = taxed ? MoneyRounding.PercentOf(more, rate.Percent, 0) : 0m;

                // The printed tax wins: with one side it is that side's tax, with both the larger side takes the rounding.
                if (less == 0m)
                {
                    moreTax = tax;
                }
                else if (more == 0m)
                {
                    lessTax = -tax;
                }
                else if (more >= less)
                {
                    moreTax = tax + lessTax;
                }
                else
                {
                    lessTax = moreTax - tax;
                }

                if (lessTax < 0m || moreTax < 0m || (less == 0m && more == 0m && tax != 0m))
                {
                    throw new DomainException("einvoice.tax_mismatch", "Tiền thuế điều chỉnh không khớp tiền hàng, hãy nhập tay hóa đơn này.");
                }

                Add(down, rate, less, lessTax);
                Add(up, rate, more, moreTax);
            }
        }

        return (
            new EInvoiceCorrectionPart(rated.Where(l => l.Amount < 0m).Select(l => l with { Amount = -l.Amount }).ToList(), down),
            new EInvoiceCorrectionPart(rated.Where(l => l.Amount > 0m).ToList(), up));
    }

    private static void Add(List<EInvoiceVatShare> shares, (VatCategory Category, decimal Percent) rate, decimal goods, decimal tax)
    {
        if (goods == 0m)
        {
            return;
        }

        var manual = rate.Category == VatCategory.Rate && tax != MoneyRounding.PercentOf(goods, rate.Percent, 0);
        shares.Add(new EInvoiceVatShare(0, rate.Category, rate.Percent, goods, tax, manual));
    }
}
