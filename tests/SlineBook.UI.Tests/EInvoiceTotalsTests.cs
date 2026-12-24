using SlineBook.Application.EInvoices;
using SlineBook.Domain.EInvoices;

namespace SlineBook.UI.Tests;

public sealed class EInvoiceTotalsTests
{
    private static EInvoiceListItem Invoice(decimal beforeTax, decimal tax, string currency = "VND", decimal rate = 1m) => new(
        Guid.NewGuid(), new DateOnly(2026, 5, 1), "1", "C26TAA", "1", "0100000001", "Seller", beforeTax, tax, beforeTax + tax,
        currency, EInvoiceIssues.None, EInvoiceRelation.None, EInvoiceStatus.New, EInvoiceSourceKind.Xml, null, null,
        ExchangeRate: rate);

    [Fact]
    public void Foreign_invoices_are_converted_at_their_own_rate()
    {
        var totals = EInvoiceTotals.Of([Invoice(1_000_000m, 80_000m), Invoice(100m, 8m, "USD", 25_400m), Invoice(10.55m, 0m, "EUR", 27_000.5m)]);

        // 10.55 x 27,000.5 = 284,855.275
        totals.ShouldBe(new EInvoiceTotals(3_824_855m, 283_200m, 4_108_055m, 2, 0));
        EInvoicePageTexts.TotalLabel(3, totals).ShouldBe("Tổng cộng (3 hóa đơn) · đã quy đổi ngoại tệ");
    }

    [Fact]
    public void Foreign_invoices_without_a_rate_are_left_out_and_counted()
    {
        var totals = EInvoiceTotals.Of([Invoice(500_000m, 40_000m), Invoice(100m, 8m, "USD"), Invoice(100m, 8m, "USD", 0m)]);

        totals.ShouldBe(new EInvoiceTotals(500_000m, 40_000m, 540_000m, 0, 2));
        EInvoicePageTexts.TotalLabel(3, totals).ShouldBe("Tổng cộng (3 hóa đơn) · chưa gồm 2 HĐ thiếu tỷ giá");
    }

    [Fact]
    public void Dong_invoices_alone_need_no_remark() =>
        EInvoicePageTexts.TotalLabel(1, EInvoiceTotals.Of([Invoice(500_000m, 40_000m)])).ShouldBe("Tổng cộng (1 hóa đơn)");
}
