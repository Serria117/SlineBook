using SlineBook.Domain.Common;
using SlineBook.Domain.EInvoices;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Domain.Tests;

/// <summary>Rules behind turning e-invoices into vouchers (ADR-057, ADR-060, ADR-061).</summary>
public sealed class EInvoiceRulesTests
{
    [Theory]
    [InlineData("8%", VatCategory.Rate, 8)]
    [InlineData("0%", VatCategory.Rate, 0)]
    [InlineData("KCT", VatCategory.Exempt, 0)]
    [InlineData("KKKNT", VatCategory.NotDeclared, 0)]
    public void Reads_vat_rate_texts(string text, VatCategory category, int percent)
    {
        VatRateText.TryParse(text, out var parsedCategory, out var parsedPercent).ShouldBeTrue();

        parsedCategory.ShouldBe(category);
        parsedPercent.ShouldBe(percent);
    }

    [Fact]
    public void Loose_name_key_drops_numbers_and_period_words()
    {
        ItemMapping.LooseKeyOf("Phí dịch vụ tư vấn tháng 09/2026").ShouldBe(ItemMapping.LooseKeyOf("Phí dịch vụ tư vấn tháng 11/2026"));
        ItemMapping.LooseKeyOf("Phí dịch vụ tư vấn quý 3").ShouldBe("phi dich vu tu van");

        // Too little left to recognise anything by.
        ItemMapping.LooseKeyOf("Cước T9/2026").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(EInvoiceRelation.None, EInvoiceIssues.None, false)]
    [InlineData(EInvoiceRelation.Adjustment, EInvoiceIssues.RelatedInvoice, true)]
    [InlineData(EInvoiceRelation.Replacement, EInvoiceIssues.RelatedInvoice, true)]
    [InlineData(EInvoiceRelation.Adjustment, EInvoiceIssues.RelatedInvoice | EInvoiceIssues.ForeignCurrency, false)]
    [InlineData(EInvoiceRelation.Adjustment, EInvoiceIssues.RelatedInvoice | EInvoiceIssues.Canceled, false)]
    public void Only_a_correction_with_nothing_else_wrong_is_handled(EInvoiceRelation relation, EInvoiceIssues issues, bool expected) =>
        EInvoicePosting.CanCorrect(relation, issues).ShouldBe(expected);

    private static EInvoiceSignedLine Signed(int no, decimal amount, string rate) => new(no, $"Dòng {no}", amount, rate);

    [Fact]
    public void An_adjustment_moving_money_between_rates_splits_into_a_decrease_and_an_increase()
    {
        // Part of a 0% amount moves to 8% and the total to pay does not change.
        var (decrease, increase) = EInvoiceCorrectionPosting.Split(
            [Signed(1, -6_555_500m, "0%"), Signed(2, 6_069_907m, "8%")], [("0%", 0m), ("8%", 485_593m)]);

        decrease.Goods.ShouldBe(6_555_500m);
        decrease.Tax.ShouldBe(0m);
        increase.Goods.ShouldBe(6_069_907m);
        increase.Tax.ShouldBe(485_593m);
        (increase.Goods + increase.Tax - decrease.Goods - decrease.Tax).ShouldBe(0m);
    }

    [Fact]
    public void A_decrease_takes_the_printed_tax_as_a_positive_amount()
    {
        var (decrease, increase) = EInvoiceCorrectionPosting.Split([Signed(1, -100_001m, "8%")], [("8%", -8_001m)]);

        increase.Lines.ShouldBeEmpty();
        var share = decrease.Vat.ShouldHaveSingleItem();
        share.GoodsAmount.ShouldBe(100_001m);
        share.VatAmount.ShouldBe(8_001m);
        share.IsManual.ShouldBeTrue();
    }

    [Fact]
    public void With_both_sides_at_one_rate_the_net_tax_matches_the_invoice()
    {
        var (decrease, increase) = EInvoiceCorrectionPosting.Split(
            [Signed(1, -300_000m, "10%"), Signed(2, 500_000m, "10%")], [("10%", 20_001m)]);

        (increase.Tax - decrease.Tax).ShouldBe(20_001m);
        decrease.Tax.ShouldBe(30_000m);
    }

    [Fact]
    public void Tax_with_no_goods_behind_it_is_left_to_hand_entry() =>
        Should.Throw<DomainException>(() => EInvoiceCorrectionPosting.Split([], [("8%", 5_000m)]));

    [Fact]
    public void A_correction_that_changes_no_money_has_no_lines()
    {
        var (decrease, increase) = EInvoiceCorrectionPosting.Split([Signed(1, 0m, "8%")], [("8%", 0m)]);

        decrease.Lines.ShouldBeEmpty();
        increase.Lines.ShouldBeEmpty();
    }
}
