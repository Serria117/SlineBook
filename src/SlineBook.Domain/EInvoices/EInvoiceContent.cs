using System.Globalization;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Domain.EInvoices;

/// <summary>Nature of an invoice line (TChat).</summary>
public static class EInvoiceLineNature
{
    public const int Goods = 1;
    public const int Promotion = 2;
    public const int CommercialDiscount = 3;
    public const int Note = 4;
    public const int Characteristic = 5;
}

/// <summary>How an invoice refers to an earlier one (TTHDLQuan/TCHDon).</summary>
public enum EInvoiceRelation
{
    None = 0,
    Replacement = 1,
    Adjustment = 2,
}

/// <summary>What the checks found; stored on the invoice so the inbox can show it.</summary>
[Flags]
public enum EInvoiceIssues
{
    None = 0,
    TotalsMismatch = 1,
    RelatedInvoice = 2,
    Replaced = 4,
    ForeignCurrency = 8,
    ZeroAmountLine = 16,
    HasFees = 32,
    UnknownVatRate = 64,
    Canceled = 128,
    MissingDetail = 256,
}

public sealed record EInvoiceLineContent(
    int Position,
    int? Nature,
    string? SellerItemCode,
    string ItemName,
    string? UnitName,
    decimal? Quantity,
    decimal? UnitPrice,
    decimal? DiscountRate,
    decimal DiscountAmount,
    decimal Amount,
    string? VatRateText);

public sealed record EInvoiceTaxContent(string VatRateText, decimal Amount, decimal TaxAmount);

public sealed record EInvoiceRelatedContent(EInvoiceRelation Relation, string? TemplateCode, string? Series, string? InvoiceNo, DateOnly? InvoiceDate);

/// <summary>An invoice as read from its source file, before any rule of the dataset is applied.</summary>
public sealed record EInvoiceContent(
    string? XmlVersion,
    string TemplateCode,
    string Series,
    string InvoiceNo,
    DateOnly InvoiceDate,
    string? TaxAuthorityCode,
    string Currency,
    decimal ExchangeRate,
    string? PaymentMethodText,
    string SellerTaxCode,
    string SellerName,
    string? SellerAddress,
    string? BuyerTaxCode,
    string? BuyerName,
    decimal TotalBeforeTax,
    decimal TotalTax,
    decimal TotalFee,
    decimal TotalAmount,
    EInvoiceRelatedContent? Related,
    IReadOnlyList<EInvoiceLineContent> Lines,
    IReadOnlyList<EInvoiceTaxContent> Taxes,
    string? BuyerAddress = null,
    bool FromSpreadsheet = false,
    EInvoiceIssues SourceIssues = EInvoiceIssues.None,
    int? PortalStatus = null);

/// <summary>Reads the tax rate text of an invoice: "8%", "KCT", "KKKNT" (ADR-055).</summary>
public static class VatRateText
{
    public static bool TryParse(string? text, out VatCategory category, out decimal percent)
    {
        category = VatCategory.Rate;
        percent = 0m;
        var value = text?.Trim().ToUpperInvariant();
        switch (value)
        {
            case "KCT":
                category = VatCategory.Exempt;
                return true;
            case "KKKNT":
                category = VatCategory.NotDeclared;
                return true;
        }

        return value is { Length: > 1 } && value.EndsWith('%')
            && decimal.TryParse(value[..^1].Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out percent)
            && percent is >= 0m and <= 100m;
    }
}

/// <summary>Checks that need only the invoice itself.</summary>
public static class EInvoiceChecks
{
    /// <summary>Invoices round line by line, so a total may differ by a dong or two.</summary>
    private const decimal Tolerance = 2m;

    public static EInvoiceIssues Evaluate(EInvoiceContent invoice)
    {
        var issues = invoice.SourceIssues;
        var hasDetail = !issues.HasFlag(EInvoiceIssues.MissingDetail);
        var priced = invoice.Lines.Where(l => l.Nature != EInvoiceLineNature.Note).ToList();

        // A discount line carries a positive amount that reduces the total.
        var lineTotal = priced.Sum(l => l.Nature == EInvoiceLineNature.CommercialDiscount ? -Math.Abs(l.Amount) : l.Amount);
        if ((hasDetail && Math.Abs(lineTotal - invoice.TotalBeforeTax) > Tolerance)
            || Math.Abs(invoice.TotalBeforeTax + invoice.TotalTax + invoice.TotalFee - invoice.TotalAmount) > Tolerance
            || (invoice.Taxes.Count > 0 && Math.Abs(invoice.Taxes.Sum(t => t.Amount) - invoice.TotalBeforeTax) > Tolerance))
        {
            issues |= EInvoiceIssues.TotalsMismatch;
        }

        if (invoice.Related is not null)
        {
            issues |= EInvoiceIssues.RelatedInvoice;
        }

        if (!string.Equals(invoice.Currency, Voucher.BaseCurrency, StringComparison.OrdinalIgnoreCase))
        {
            issues |= EInvoiceIssues.ForeignCurrency;
        }

        if (priced.Any(l => l.Amount == 0m))
        {
            issues |= EInvoiceIssues.ZeroAmountLine;
        }

        if (invoice.TotalFee != 0m)
        {
            issues |= EInvoiceIssues.HasFees;
        }

        if (priced.Select(l => l.VatRateText).Concat(invoice.Taxes.Select(t => t.VatRateText))
            .Any(t => !string.IsNullOrWhiteSpace(t) && !VatRateText.TryParse(t, out _, out _)))
        {
            issues |= EInvoiceIssues.UnknownVatRate;
        }

        return issues;
    }
}
