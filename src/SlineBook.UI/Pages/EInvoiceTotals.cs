using SlineBook.Application.EInvoices;
using SlineBook.Domain.Vouchers;

namespace SlineBook.UI;

/// <summary>Totals of a list of invoices in dong; foreign amounts are converted at the rate written on each invoice.</summary>
/// <param name="Converted">Foreign invoices included after conversion.</param>
/// <param name="WithoutRate">Foreign invoices left out because they carry no exchange rate.</param>
public sealed record EInvoiceTotals(decimal BeforeTax, decimal Tax, decimal Amount, int Converted, int WithoutRate)
{
    public static EInvoiceTotals Of(IEnumerable<EInvoiceListItem> rows)
    {
        decimal beforeTax = 0m, tax = 0m, amount = 0m;
        int converted = 0, withoutRate = 0;
        foreach (var row in rows)
        {
            if (string.Equals(row.Currency, Voucher.BaseCurrency, StringComparison.OrdinalIgnoreCase))
            {
                beforeTax += row.TotalBeforeTax;
                tax += row.TotalTax;
                amount += row.TotalAmount;
                continue;
            }

            // A source without a rate is read as 1, which is never the rate of a foreign currency.
            if (row.ExchangeRate is <= 0m or 1m)
            {
                withoutRate++;
                continue;
            }

            converted++;
            beforeTax += InDong(row.TotalBeforeTax, row.ExchangeRate);
            tax += InDong(row.TotalTax, row.ExchangeRate);
            amount += InDong(row.TotalAmount, row.ExchangeRate);
        }

        return new EInvoiceTotals(beforeTax, tax, amount, converted, withoutRate);
    }

    private static decimal InDong(decimal value, decimal rate) => MoneyRounding.Round(value * rate, 0);
}
