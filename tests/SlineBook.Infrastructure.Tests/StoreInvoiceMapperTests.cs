using SlineBook.Application.SlineStore;
using SlineBook.Domain.EInvoices;
using SlineBook.Infrastructure.EInvoices;

namespace SlineBook.Infrastructure.Tests;

public sealed class StoreInvoiceMapperTests
{
    private static readonly StoreInvoiceMapper Mapper = new(new EInvoiceFileReader());

    private static readonly EInvoiceSamples.Invoice Invoice =
        new("15", "0100000001", "0200000002", [new EInvoiceSamples.Line("Dịch vụ", 1_000_000m)]);

    [Theory]
    [InlineData("Original", 1, EInvoiceIssues.None)]
    [InlineData("Replacement", 2, EInvoiceIssues.RelatedInvoice)]
    [InlineData("Adjustment", 3, EInvoiceIssues.RelatedInvoice)]
    [InlineData("Replaced", 4, EInvoiceIssues.Replaced)]
    [InlineData("Adjusted", 5, EInvoiceIssues.None)]
    [InlineData("Canceled", 6, EInvoiceIssues.Canceled)]
    public void The_status_of_the_record_wins_over_the_detail(string status, int portalStatus, EInvoiceIssues issues)
    {
        // The detail JSON was fetched when the invoice was canceled or new: whatever it says, the record is newer.
        foreach (var stale in new[] { 1, 6 })
        {
            var read = Mapper.Map(InvoiceStoreSamples.Record(Invoice, status, detailStatus: stale), []);

            read.Kind.ShouldBe(EInvoiceSourceKind.PortalJson);
            read.Content!.PortalStatus.ShouldBe(portalStatus);
            EInvoiceChecks.Evaluate(read.Content).ShouldBe(issues);
        }
    }

    [Theory]
    [InlineData("Original", EInvoiceIssues.MissingDetail)]
    [InlineData("Canceled", EInvoiceIssues.MissingDetail | EInvoiceIssues.Canceled)]
    [InlineData("Replacement", EInvoiceIssues.MissingDetail | EInvoiceIssues.RelatedInvoice)]
    public void Without_detail_the_record_gives_the_figures_and_no_lines(string status, EInvoiceIssues issues)
    {
        var read = Mapper.Map(InvoiceStoreSamples.Record(Invoice, status, withDetail: false), []);

        read.Kind.ShouldBe(EInvoiceSourceKind.Spreadsheet);
        read.RawSource.ShouldBeNull();
        read.Content!.FromSpreadsheet.ShouldBeFalse();
        read.Content.TemplateCode.ShouldBe("1");
        read.Content.Lines.ShouldBeEmpty();
        read.Content.TotalAmount.ShouldBe(1_080_000m);
        EInvoiceChecks.Evaluate(read.Content).ShouldBe(issues);
    }

    [Fact]
    public void A_detail_of_another_invoice_or_without_the_missing_lines_is_not_used()
    {
        var other = InvoiceStoreSamples.Record(Invoice) with { Shdon = "16" };
        var empty = InvoiceStoreSamples.Record(Invoice with { Lines = [] }) with { DetailStatus = "NoLines" };

        Mapper.Map(other, []).Kind.ShouldBe(EInvoiceSourceKind.Spreadsheet);
        Mapper.Map(empty, []).Kind.ShouldBe(EInvoiceSourceKind.Spreadsheet);
    }

    [Fact]
    public void The_stores_relation_is_used_and_an_explanation_is_ignored()
    {
        var record = InvoiceStoreSamples.Record(Invoice, "Replacement");
        var explanation = new StoreRelation(record.Key, "Explanation", "1", "C26TAA", "3", null);
        var replacement = new StoreRelation(record.Key, "Replacement", "1", "C26TAA", "7", "2026-04-01");

        var related = Mapper.Map(record, [explanation, replacement]).Content!.Related;

        related.ShouldBe(new EInvoiceRelatedContent(EInvoiceRelation.Replacement, "1", "C26TAA", "7", new DateOnly(2026, 4, 1)));
        Mapper.Map(record, [explanation]).Content!.Related.ShouldBeNull();
    }

    [Theory]
    [InlineData("0200000002_Purchase_Standard_0100000001_1_C26TAA_15", true)]
    [InlineData("0200000002_Sold_Pos_KHONGMST_1_KHONGKH_15", true)]
    [InlineData("0200000002_Other_Standard_0100000001_1_C26TAA_15", false)]
    [InlineData("not-a-key", false)]
    public void Store_keys_are_taken_apart_or_refused(string key, bool accepted) =>
        (StoreInvoiceKey.TryParse(key) is not null).ShouldBe(accepted);
}
