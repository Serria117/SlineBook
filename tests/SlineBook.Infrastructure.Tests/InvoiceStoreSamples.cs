using SlineBook.Application.SlineStore;

namespace SlineBook.Infrastructure.Tests;

/// <summary>Records as the SLINE invoice store sends them, built from the same made-up invoices as the other tests.</summary>
internal static class InvoiceStoreSamples
{
    public static string Key(EInvoiceSamples.Invoice invoice, string owner, string kind = "Purchase") =>
        $"{owner}_{kind}_Standard_{invoice.SellerTaxCode}_1_{invoice.Series}_{invoice.No}";

    /// <param name="detailStatus">The <c>tthai</c> written in the detail JSON.</param>
    public static StoreInvoice Record(
        EInvoiceSamples.Invoice invoice, string status = "Original", bool withDetail = true, int detailStatus = 1,
        string kind = "Purchase", string? owner = null)
    {
        var goods = invoice.Lines.Sum(l => l.Amount);
        var tax = Math.Round(goods * 0.08m, 0, MidpointRounding.AwayFromZero);
        return new StoreInvoice(
            Key(invoice, owner ?? invoice.BuyerTaxCode, kind), kind, "Standard", invoice.Date, "1", invoice.Series, invoice.No,
            "9901", invoice.SellerTaxCode, invoice.SellerName, "Địa chỉ người bán", invoice.BuyerTaxCode, invoice.BuyerName,
            "Địa chỉ người mua", "VND", 1m, goods, tax, goods + tax, 0m, status, withDetail ? "Ok" : "NotRequested",
            withDetail ? EInvoiceSamples.PortalJson(invoice, status: detailStatus).Content : null);
    }
}
