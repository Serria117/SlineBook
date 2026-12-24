using SlineBook.Domain.EInvoices;

namespace SlineBook.Application.SlineStore;

/// <summary>
/// The store's invoice key, <c>{owner}_{Kind}_{Source}_{seller}_{template}_{series}_{no}</c>, taken apart to find the
/// invoice here. The store drops spaces and the characters a file name cannot have from every part.
/// </summary>
public sealed record StoreInvoiceKey(
    EInvoiceDirection Direction, string SellerTaxCode, string TemplateCode, string Series, string InvoiceNo)
{
    private const string Removed = "\\/:*?\"<>|";

    public static StoreInvoiceKey? TryParse(string? key)
    {
        if (key?.Split('_') is not [_, var kind, _, var seller, var template, var series, var number])
        {
            return null;
        }

        EInvoiceDirection direction;
        if (kind.Equals("Purchase", StringComparison.OrdinalIgnoreCase))
        {
            direction = EInvoiceDirection.Purchase;
        }
        else if (kind.Equals("Sold", StringComparison.OrdinalIgnoreCase) || kind.Equals("Sale", StringComparison.OrdinalIgnoreCase))
        {
            direction = EInvoiceDirection.Sale;
        }
        else
        {
            return null;
        }

        var parsed = new StoreInvoiceKey(
            direction,
            EInvoice.NormalizeTaxCode(seller == "KHONGMST" ? null : seller),
            template.Trim(),
            series == "KHONGKH" ? string.Empty : Clean(series),
            EInvoice.NormalizeInvoiceNo(number));
        return parsed.InvoiceNo.Length == 0 ? null : parsed;
    }

    /// <summary>A stored invoice without a template code stands for any, as the import itself does.</summary>
    public bool Matches(EInvoice invoice) =>
        invoice.Direction == Direction
        && invoice.SellerTaxCode == SellerTaxCode
        && invoice.InvoiceNo == InvoiceNo
        && (invoice.TemplateCode == TemplateCode || invoice.TemplateCode.Length == 0 || TemplateCode.Length == 0)
        && Clean(invoice.Series) == Series;

    private static string Clean(string series) =>
        new(series.Where(c => !char.IsWhiteSpace(c) && !Removed.Contains(c)).Select(char.ToUpperInvariant).ToArray());
}
