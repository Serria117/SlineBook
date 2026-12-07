using SlineBook.Domain.Common;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Domain.Tests;

public class VatLineTests
{
    private static readonly Guid A = Guid.CreateVersion7();
    private static readonly Guid B = Guid.CreateVersion7();
    private static readonly Guid C = Guid.CreateVersion7();
    private static readonly DateOnly Day = new(2026, 12, 6);

    private static Voucher Invoice() =>
        Voucher.Create(VoucherType.PurchaseInvoice, "MH00001", new VoucherHeader(Day, Day));

    private static VoucherLineInput[] TaxLine(int? vatLineNo = null) =>
    [
        new VoucherLineInput(A, B, 1_000m),
        new VoucherLineInput(C, B, 100m, Kind: VoucherLineKind.Tax, VatLineNo: vatLineNo),
    ];

    [Fact]
    public void Tax_amount_is_goods_times_rate_rounded_away_from_zero_unless_manual()
    {
        var voucher = Invoice();
        voucher.ReplaceLines(
            TaxLine(1),
            [new VatLineInput(VatDirection.Input, 1_005m, 10m, 0m)]);

        voucher.VatLines.Single().VatAmount.ShouldBe(101m); // 100,5 rounds to 101

        voucher.ReplaceLines(
            TaxLine(1),
            [new VatLineInput(VatDirection.Input, 1_005m, 10m, 100m, IsVatAmountManual: true)]);

        voucher.VatLines.Single().VatAmount.ShouldBe(100m);
        voucher.VatLines.Single().IsVatAmountManual.ShouldBeTrue();
    }

    [Fact]
    public void An_invoice_can_carry_several_rates_numbered_in_order()
    {
        var voucher = Invoice();
        voucher.ReplaceLines(
            TaxLine(2),
            [
                new VatLineInput(VatDirection.Input, 1_000m, 8m, 0m),
                new VatLineInput(VatDirection.Input, 500m, 10m, 0m, IsDeductible: false),
            ]);

        voucher.VatLines.Select(v => v.LineNo).ShouldBe([1, 2]);
        voucher.VatLines.Select(v => v.VatAmount).ShouldBe([80m, 50m]);
        voucher.Lines.Single(l => l.Kind == VoucherLineKind.Tax).VatLineId.ShouldBe(voucher.VatLines[1].Id);
    }

    [Fact]
    public void Only_a_tax_line_can_be_linked_and_the_vat_line_must_exist()
    {
        var voucher = Invoice();
        var vat = new[] { new VatLineInput(VatDirection.Input, 1_000m, 10m, 0m) };

        Should.Throw<DomainException>(() => voucher.ReplaceLines([new VoucherLineInput(A, B, 1_000m, VatLineNo: 1)], vat))
            .Code.ShouldBe("voucher.vat_link_not_tax");
        Should.Throw<DomainException>(() => voucher.ReplaceLines(TaxLine(2), vat))
            .Code.ShouldBe("voucher.vat_link_invalid");
    }

    [Theory]
    [InlineData(-1, 10, 0, "vat.goods_amount_invalid")]
    [InlineData(1000, -1, 0, "vat.rate_invalid")]
    [InlineData(1000, 101, 0, "vat.rate_invalid")]
    public void Invalid_amounts_and_rates_are_rejected(int goods, int rate, int vat, string code)
    {
        var voucher = Invoice();
        Should.Throw<DomainException>(() => voucher.ReplaceLines(TaxLine(), [new VatLineInput(VatDirection.Input, goods, rate, vat)]))
            .Code.ShouldBe(code);
    }

    [Fact]
    public void A_manual_negative_tax_amount_and_a_mid_month_filing_period_are_rejected()
    {
        var voucher = Invoice();
        Should.Throw<DomainException>(() => voucher.ReplaceLines(TaxLine(), [new VatLineInput(VatDirection.Output, 1_000m, 10m, -5m, IsVatAmountManual: true)]))
            .Code.ShouldBe("vat.amount_invalid");
        Should.Throw<DomainException>(() => voucher.ReplaceLines(TaxLine(), [new VatLineInput(VatDirection.Output, 1_000m, 10m, 0m, FilingPeriodStart: new DateOnly(2026, 12, 15))]))
            .Code.ShouldBe("vat.period_invalid");
        voucher.ReplaceLines(TaxLine(), [new VatLineInput(VatDirection.Output, 1_000m, 10m, 0m, FilingPeriodStart: new DateOnly(2026, 12, 1))]);
        voucher.VatLines.Single().FilingPeriodStart.ShouldBe(new DateOnly(2026, 12, 1));
    }

    [Fact]
    public void Invoice_text_fields_are_trimmed_and_length_checked()
    {
        var voucher = Invoice();
        voucher.ReplaceLines(TaxLine(), [new VatLineInput(VatDirection.Input, 1_000m, 10m, 0m, InvoiceSeries: " 1C26TAA ", InvoiceNo: "  ", PartnerTaxCode: "0100109106")]);
        var line = voucher.VatLines.Single();
        line.InvoiceSeries.ShouldBe("1C26TAA");
        line.InvoiceNo.ShouldBeNull();

        Should.Throw<DomainException>(() => voucher.ReplaceLines(TaxLine(), [new VatLineInput(VatDirection.Input, 1_000m, 10m, 0m, InvoiceNo: new string('1', 31))]))
            .Code.ShouldBe("vat.invoice_no_too_long");
    }
}

public class VatFilingPeriodsTests
{
    [Theory]
    [InlineData(2026, 5, 20, 2026, 5, 1)]
    [InlineData(2026, 12, 31, 2026, 12, 1)]
    public void Monthly_filers_file_from_the_first_of_the_month(int y, int m, int d, int ey, int em, int ed) =>
        SlineBook.Domain.Policies.VatFilingPeriods.StartOf(new DateOnly(y, m, d), SlineBook.Domain.Policies.VatFilingPeriod.Monthly)
            .ShouldBe(new DateOnly(ey, em, ed));

    [Theory]
    [InlineData(2026, 1, 1, 2026, 1, 1)]
    [InlineData(2026, 3, 31, 2026, 1, 1)]
    [InlineData(2026, 5, 20, 2026, 4, 1)]
    [InlineData(2026, 12, 31, 2026, 10, 1)]
    public void Quarterly_filers_file_from_the_first_of_the_calendar_quarter(int y, int m, int d, int ey, int em, int ed) =>
        SlineBook.Domain.Policies.VatFilingPeriods.StartOf(new DateOnly(y, m, d), SlineBook.Domain.Policies.VatFilingPeriod.Quarterly)
            .ShouldBe(new DateOnly(ey, em, ed));
}
