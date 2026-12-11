using SlineBook.Application.EInvoices;
using SlineBook.Domain.EInvoices;
using SlineBook.Infrastructure.EInvoices;

namespace SlineBook.Infrastructure.Tests;

/// <summary>Which source an invoice remembers when better or poorer ones arrive (ADR-062); no database.</summary>
public sealed class EInvoiceSourceKindTests
{
    private static ReadEInvoice Sample() =>
        new EInvoiceFileReader()
            .Read(EInvoiceSamples.Xml(new("1", "0100000001", "0100000002",
                [new EInvoiceSamples.Line("Phí dịch vụ", 1_000_000m)])))
            .ShouldHaveSingleItem();

    [Fact]
    public void An_invoice_created_from_xml_remembers_xml()
    {
        var read = Sample();
        read.Kind.ShouldBe(EInvoiceSourceKind.Xml);

        EInvoice.Create(EInvoiceDirection.Purchase, read.Content!, read.Kind).SourceKind.ShouldBe(EInvoiceSourceKind.Xml);
    }

    [Fact]
    public void A_poorer_source_never_replaces_a_better_one()
    {
        var read = Sample();
        var invoice = EInvoice.Create(EInvoiceDirection.Purchase, read.Content!, EInvoiceSourceKind.PortalJson);

        invoice.NoteSource(EInvoiceSourceKind.Spreadsheet);
        invoice.SourceKind.ShouldBe(EInvoiceSourceKind.PortalJson);

        invoice.NoteSource(EInvoiceSourceKind.Xml);
        invoice.SourceKind.ShouldBe(EInvoiceSourceKind.Xml);
    }
}
