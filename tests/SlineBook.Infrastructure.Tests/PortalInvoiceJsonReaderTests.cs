using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using SlineBook.Application.EInvoices;
using SlineBook.Domain.EInvoices;
using SlineBook.Infrastructure.Portal.Gdt;

namespace SlineBook.Infrastructure.Tests;

/// <summary>
/// Reading the detail JSON of hoadondientu.gdt.gov.vn. The samples are made up in the same shape the portal uses;
/// no real company or invoice data (rule 6).
/// </summary>
public sealed class PortalInvoiceJsonReaderTests
{
    private static EInvoiceSamples.Invoice Sample(params EInvoiceSamples.Line[] lines) =>
        new("1", "0100000001", "0100000002", lines);

    private static ReadEInvoice Read(EInvoiceSamples.Invoice invoice) =>
        PortalInvoiceJsonReader.Read("portal.json", EInvoiceSamples.PortalJson(invoice).Content);

    private static ReadEInvoice ReadChanged(EInvoiceSamples.Invoice invoice, Action<JsonNode> change)
    {
        var node = JsonNode.Parse(EInvoiceSamples.PortalJson(invoice).Content)!;
        change(node);
        return PortalInvoiceJsonReader.Read("portal.json", Encoding.UTF8.GetBytes(node.ToJsonString()));
    }

    [Fact]
    public void Reads_the_header_lines_and_tax_of_the_portals_detail_json()
    {
        var read = Read(Sample(
            new EInvoiceSamples.Line("Phí dịch vụ", 1_000_000m, Code: "DV01"),
            new EInvoiceSamples.Line("Giấy in", 200_000m, "10%")));

        read.Error.ShouldBeNull();
        read.Kind.ShouldBe(EInvoiceSourceKind.PortalJson);
        read.Xml.ShouldBeEmpty();
        read.RawSource.ShouldNotBeNull();

        var content = read.Content!;
        content.Series.ShouldBe("C26TAA");
        content.InvoiceNo.ShouldBe("1");
        content.InvoiceDate.ShouldBe(new DateOnly(2026, 5, 10));
        content.SellerTaxCode.ShouldBe("0100000001");
        content.SellerName.ShouldBe("Công ty Bán Thử");
        content.BuyerTaxCode.ShouldBe("0100000002");
        content.TotalBeforeTax.ShouldBe(1_200_000m);
        content.TotalTax.ShouldBe(100_000m);
        content.TotalAmount.ShouldBe(1_300_000m);
        content.Lines.Count.ShouldBe(2);
        content.Lines[0].SellerItemCode.ShouldBe("DV01");
        content.Lines[0].UnitName.ShouldBe("Gói");
        content.Taxes.Select(t => t.TaxAmount).ShouldBe([80_000m, 20_000m]);
    }

    [Theory]
    [InlineData("2026-10-05")]
    [InlineData("2026-11-01")]
    public void Reads_the_invoice_date_in_vietnam_time_not_in_utc(string date)
    {
        // The portal writes local midnight as 17:00Z of the day before; reading it in UTC moves the day back one,
        // which at a month end also moves the invoice into the wrong tax period.
        var read = Read(new("1", "0100000001", "0100000002", [new EInvoiceSamples.Line("Phí", 1_000_000m)], Date: date));

        read.Content!.InvoiceDate.ShouldBe(DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Reads_a_numeric_invoice_number_as_text()
    {
        var read = PortalInvoiceJsonReader.Read("portal.json", EInvoiceSamples.PortalJson(Sample(new EInvoiceSamples.Line("Phí", 1_000_000m))).Content);
        read.Content!.InvoiceNo.ShouldBe("1");

        var changed = ReadChanged(Sample(new EInvoiceSamples.Line("Phí", 1_000_000m)), node => node["shdon"] = 69);
        changed.Content!.InvoiceNo.ShouldBe("69");
    }

    [Fact]
    public void Keeps_foreign_currency_rate_and_fees()
    {
        var read = ReadChanged(
            new("1", "0100000001", "0100000002", [new EInvoiceSamples.Line("Phí", 1_000_000m)]),
            node =>
            {
                node["dvtte"] = "USD";
                node["tgia"] = 24_500m;
                node["tgtphi"] = 50_000m;
                node["tgtttbso"] = 1_130_000m;
            });

        var content = read.Content!;
        content.Currency.ShouldBe("USD");
        content.ExchangeRate.ShouldBe(24_500m);
        content.TotalFee.ShouldBe(50_000m);
        content.TotalBeforeTax.ShouldBe(1_000_000m);
        content.TotalAmount.ShouldBe(1_130_000m);

        var invoice = EInvoice.Create(EInvoiceDirection.Purchase, content, EInvoiceSourceKind.PortalJson);
        invoice.Issues.HasFlag(EInvoiceIssues.ForeignCurrency).ShouldBeTrue();
        invoice.Issues.HasFlag(EInvoiceIssues.HasFees).ShouldBeTrue();
        invoice.Issues.HasFlag(EInvoiceIssues.TotalsMismatch).ShouldBeFalse();
    }

    [Fact]
    public void Flags_an_invoice_that_refers_to_another_without_guessing_the_kind()
    {
        // The payload has the flag and the original invoice's keys, but nothing that says replacement or
        // adjustment; guessing would be worse than asking the user to pick the original.
        var read = ReadChanged(Sample(new EInvoiceSamples.Line("Phí", 1_000_000m)), node => node["tthdclquan"] = true);

        var content = read.Content!;
        content.Related.ShouldBeNull();
        content.SourceIssues.HasFlag(EInvoiceIssues.RelatedInvoice).ShouldBeTrue();

        var invoice = EInvoice.Create(EInvoiceDirection.Purchase, content, EInvoiceSourceKind.PortalJson);
        invoice.Issues.HasFlag(EInvoiceIssues.RelatedInvoice).ShouldBeTrue();
        EInvoicePosting.CanGenerate(invoice.Issues).ShouldBeFalse();
    }

    [Theory]
    [InlineData(2, EInvoiceRelation.Replacement)]
    [InlineData(3, EInvoiceRelation.Adjustment)]
    public void Reads_the_invoice_the_portal_says_it_replaces_or_adjusts(int status, EInvoiceRelation expected)
    {
        var json = EInvoiceSamples.PortalJson(
            Sample(new EInvoiceSamples.Line("Phí", 1_000_000m)),
            status: status,
            originalSeries: "C26TAA",
            originalNo: "00000007").Content;

        var content = PortalInvoiceJsonReader.Read("portal.json", json).Content!;

        content.PortalStatus.ShouldBe(status);
        content.Related.ShouldNotBeNull();
        content.Related.Relation.ShouldBe(expected);
        content.Related.Series.ShouldBe("C26TAA");
        content.Related.InvoiceNo.ShouldBe("00000007");
    }

    [Theory]
    [InlineData(4, EInvoiceIssues.Replaced)]
    [InlineData(6, EInvoiceIssues.Canceled)]
    public void Reads_a_replaced_or_canceled_invoice(int status, EInvoiceIssues expected)
    {
        var json = EInvoiceSamples.PortalJson(Sample(new EInvoiceSamples.Line("Phí", 1_000_000m)), status: status).Content;

        var content = PortalInvoiceJsonReader.Read("portal.json", json).Content!;

        content.PortalStatus.ShouldBe(status);
        content.Related.ShouldBeNull();
        content.SourceIssues.HasFlag(expected).ShouldBeTrue();

        var invoice = EInvoice.Create(EInvoiceDirection.Purchase, content, EInvoiceSourceKind.PortalJson);
        EInvoicePosting.CanGenerate(invoice.Issues).ShouldBeFalse();
    }

    [Fact]
    public void Rejects_a_response_that_is_not_an_invoice()
    {
        var read = PortalInvoiceJsonReader.Read("portal.json", Encoding.UTF8.GetBytes("""{"message":"Không có quyền xem hóa đơn này"}"""));

        read.Content.ShouldBeNull();
        read.Error.ShouldNotBeNull();
        read.Kind.ShouldBe(EInvoiceSourceKind.PortalJson);
    }
}
