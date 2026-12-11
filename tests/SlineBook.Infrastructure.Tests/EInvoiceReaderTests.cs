using System.IO.Compression;
using System.Text;
using SlineBook.Application.EInvoices;
using SlineBook.Domain.EInvoices;
using SlineBook.Infrastructure.EInvoices;
using Line = SlineBook.Infrastructure.Tests.EInvoiceSamples.Line;

namespace SlineBook.Infrastructure.Tests;

/// <summary>Reading e-invoice XML, ZIP and the SlineEtax workbook; no database.</summary>
public sealed class EInvoiceReaderTests
{
    private static readonly EInvoiceFileReader Reader = new();

    private static EInvoiceSourceFile Sample(string no = "00000012", EInvoiceSamples.Related? related = null) => EInvoiceSamples.Xml(
        new(no, "0100000001", "0100000002", [new Line("Phí dịch vụ", 1_000_000m, Code: "DV01"), new Line("Giấy in", 200_000m, "10%")], Relation: related));

    [Fact]
    public void Reads_header_lines_taxes_and_ignores_an_empty_related_block()
    {
        var read = Reader.Read(Sample()).ShouldHaveSingleItem();

        read.Error.ShouldBeNull();
        var content = read.Content!;
        content.Series.ShouldBe("C26TAA");
        content.InvoiceDate.ShouldBe(new DateOnly(2026, 5, 10));
        content.SellerTaxCode.ShouldBe("0100000001");
        content.BuyerTaxCode.ShouldBe("0100000002");
        content.TotalBeforeTax.ShouldBe(1_200_000m);
        content.TotalTax.ShouldBe(100_000m);
        content.TotalAmount.ShouldBe(1_300_000m);
        content.Related.ShouldBeNull();
        content.Lines.Count.ShouldBe(2);
        content.Lines[0].SellerItemCode.ShouldBe("DV01");
        content.Taxes.Select(t => t.TaxAmount).ShouldBe([80_000m, 20_000m]);
    }

    [Theory]
    [InlineData(1, EInvoiceRelation.Replacement)]
    [InlineData(2, EInvoiceRelation.Adjustment)]
    public void Reads_the_invoice_being_corrected(int kind, EInvoiceRelation expected)
    {
        var related = Reader.Read(Sample(related: new(kind, "C26TAA", "00000007")))[0].Content!.Related!;

        related.Relation.ShouldBe(expected);
        related.Series.ShouldBe("C26TAA");
        related.InvoiceNo.ShouldBe("00000007");
    }

    [Fact]
    public void A_zip_gives_one_result_per_xml_and_a_bad_file_does_not_stop_the_others()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in new[] { ("a.xml", Sample("1").Content), ("b.xml", Encoding.UTF8.GetBytes("<hong>")) })
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write(content);
            }
        }

        var read = Reader.Read(new EInvoiceSourceFile("goi.zip", stream.ToArray()));

        read.Count.ShouldBe(2);
        read.Count(r => r.Content is not null).ShouldBe(1);
        read.Count(r => r.Error is not null).ShouldBe(1);
    }

    [Theory]
    [InlineData("a.xml", "<root/>")]
    [InlineData("a.xml", "not xml")]
    [InlineData("a.xlsx", "not a workbook")]
    public void Refuses_files_that_are_not_invoices(string name, string text)
    {
        var read = Reader.Read(new EInvoiceSourceFile(name, Encoding.UTF8.GetBytes(text))).ShouldHaveSingleItem();

        read.Content.ShouldBeNull();
        read.Error.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Workbook_sales_carry_the_company_as_seller_and_discounts_as_positive_lines()
    {
        var file = EInvoiceSamples.Workbook(true, "0100000009",
        [
            new("15", "0100000002", "Khách Thử", [new Line("Dịch vụ", 1_000_000m), new Line("Chiết khấu", 100_000m, Nature: 3)]),
        ]);

        var content = Reader.Read(file).ShouldHaveSingleItem().Content!;

        content.SellerTaxCode.ShouldBe("0100000009");
        content.BuyerTaxCode.ShouldBe("0100000002");
        content.FromSpreadsheet.ShouldBeTrue();
        content.TotalBeforeTax.ShouldBe(900_000m);
        content.Lines[1].Nature.ShouldBe(EInvoiceLineNature.CommercialDiscount);
        content.Lines[1].Amount.ShouldBe(100_000m);
        content.Taxes.ShouldHaveSingleItem().TaxAmount.ShouldBe(72_000m);
    }

    [Fact]
    public void Workbook_status_marks_missing_detail_cancelled_and_replacements()
    {
        var line = new[] { new Line("Dịch vụ", 100_000m) };
        var file = EInvoiceSamples.Workbook(false, "0100000009",
        [
            new("1", "0100000001", "Người bán", line, HasDetail: false),
            new("2", "0100000001", "Người bán", line, "Hóa đơn đã bị hủy"),
            new("3", "0100000001", "Người bán", line, "Hóa đơn thay thế"),
            new("4", "0100000001", "Người bán", line, "Hóa đơn điều chỉnh"),
        ]);

        var read = Reader.Read(file).Select(r => r.Content!).ToDictionary(c => c.InvoiceNo);

        read["1"].SourceIssues.HasFlag(EInvoiceIssues.MissingDetail).ShouldBeTrue();
        read["2"].SourceIssues.HasFlag(EInvoiceIssues.Canceled).ShouldBeTrue();
        read["3"].Related!.Relation.ShouldBe(EInvoiceRelation.Replacement);
        read["4"].Related!.Relation.ShouldBe(EInvoiceRelation.Adjustment);
        read["4"].SellerTaxCode.ShouldBe("0100000001");
    }
}
