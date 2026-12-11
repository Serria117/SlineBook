using SlineBook.Domain.Common;

namespace SlineBook.Domain.EInvoices;

public enum EInvoiceDirection
{
    Purchase = 1,
    Sale = 2,
}

public enum EInvoiceStatus
{
    New = 1,
    Ignored = 2,
}

/// <summary>
/// Where an invoice was read from, worst to best. A better source replaces a poorer one (ADR-062): an original XML
/// is the legal file, the portal's detail JSON has the lines and the current state, a workbook is a summary.
/// </summary>
public enum EInvoiceSourceKind
{
    Spreadsheet = 1,
    PortalJson = 2,
    Xml = 3,
}

/// <summary>
/// An electronic invoice kept in the inbox of a dataset, with its original file (ADR-056). It is not an accounting
/// record: vouchers are made from it and linked to it.
/// </summary>
public sealed class EInvoice : AuditableEntity
{
    public const int TemplateMaxLength = 10;
    public const int SeriesMaxLength = 20;
    public const int InvoiceNoMaxLength = 30;
    public const int TaxCodeMaxLength = 20;
    public const int NameMaxLength = 400;
    public const int AddressMaxLength = 500;
    public const int SearchTextMaxLength = 1000;

    private readonly List<EInvoiceLine> _lines = [];
    private readonly List<EInvoiceTax> _taxes = [];

    private EInvoice()
    {
    }

    public EInvoiceDirection Direction { get; private set; }

    public string SellerTaxCode { get; private set; } = string.Empty;

    public string TemplateCode { get; private set; } = string.Empty;

    public string Series { get; private set; } = string.Empty;

    /// <summary>Without leading zeros, so the same invoice is recognised however its number was written.</summary>
    public string InvoiceNo { get; private set; } = string.Empty;

    public DateOnly InvoiceDate { get; private set; }

    public string SellerName { get; private set; } = string.Empty;

    public string? SellerAddress { get; private set; }

    public string? BuyerTaxCode { get; private set; }

    public string? BuyerName { get; private set; }

    public string? BuyerAddress { get; private set; }

    /// <summary>Tax code of the other side: the seller of a purchase, the buyer of a sale (empty for a retail buyer).</summary>
    public string PartyTaxCode => Direction == EInvoiceDirection.Purchase ? SellerTaxCode : BuyerTaxCode ?? string.Empty;

    public string PartyName => Direction == EInvoiceDirection.Purchase ? SellerName : BuyerName ?? string.Empty;

    public string? PartyAddress => Direction == EInvoiceDirection.Purchase ? SellerAddress : BuyerAddress;

    public string? TaxAuthorityCode { get; private set; }

    public string? XmlVersion { get; private set; }

    public string Currency { get; private set; } = "VND";

    public decimal ExchangeRate { get; private set; } = 1m;

    public string? PaymentMethodText { get; private set; }

    public decimal TotalBeforeTax { get; private set; }

    public decimal TotalTax { get; private set; }

    public decimal TotalFee { get; private set; }

    public decimal TotalAmount { get; private set; }

    public EInvoiceRelation Relation { get; private set; }

    public string? RelatedTemplateCode { get; private set; }

    public string? RelatedSeries { get; private set; }

    public string? RelatedInvoiceNo { get; private set; }

    public EInvoiceIssues Issues { get; private set; }

    /// <summary>The best source this invoice has been read from; a poorer source never lowers it.</summary>
    public EInvoiceSourceKind SourceKind { get; private set; } = EInvoiceSourceKind.Spreadsheet;

    public EInvoiceStatus Status { get; private set; } = EInvoiceStatus.New;

    public string SearchText { get; private set; } = string.Empty;

    public IReadOnlyList<EInvoiceLine> Lines => _lines;

    public IReadOnlyList<EInvoiceTax> Taxes => _taxes;

    public static string NormalizeTaxCode(string? value) => (value ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal).Trim();

    public static string NormalizeInvoiceNo(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        var trimmed = text.TrimStart('0');
        return trimmed.Length == 0 && text.Length > 0 ? "0" : trimmed;
    }

    public static EInvoice Create(EInvoiceDirection direction, EInvoiceContent content, EInvoiceSourceKind sourceKind)
    {
        var invoice = new EInvoice
        {
            Direction = direction,
            SourceKind = sourceKind,
            SellerTaxCode = Required(NormalizeTaxCode(content.SellerTaxCode), TaxCodeMaxLength, "mã số thuế người bán"),
            // A SlineEtax workbook has no template code; it is left empty rather than guessed.
            TemplateCode = content.FromSpreadsheet ? string.Empty : Required(content.TemplateCode, TemplateMaxLength, "mẫu số hóa đơn"),
            Series = Required(content.Series, SeriesMaxLength, "ký hiệu hóa đơn").ToUpperInvariant(),
            InvoiceNo = Required(NormalizeInvoiceNo(content.InvoiceNo), InvoiceNoMaxLength, "số hóa đơn"),
            InvoiceDate = content.InvoiceDate,
            SellerName = Required(Cut(content.SellerName, NameMaxLength), NameMaxLength, "tên người bán"),
            SellerAddress = Cut(content.SellerAddress, AddressMaxLength),
            BuyerTaxCode = Cut(NormalizeTaxCode(content.BuyerTaxCode), TaxCodeMaxLength),
            BuyerName = Cut(content.BuyerName, NameMaxLength),
            BuyerAddress = Cut(content.BuyerAddress, AddressMaxLength),
            TaxAuthorityCode = Cut(content.TaxAuthorityCode, 100),
            XmlVersion = Cut(content.XmlVersion, 20),
            Currency = Cut(content.Currency, 3)?.ToUpperInvariant() ?? "VND",
            ExchangeRate = content.ExchangeRate,
            PaymentMethodText = Cut(content.PaymentMethodText, 100),
            TotalBeforeTax = content.TotalBeforeTax,
            TotalTax = content.TotalTax,
            TotalFee = content.TotalFee,
            TotalAmount = content.TotalAmount,
            Relation = content.Related?.Relation ?? EInvoiceRelation.None,
            RelatedTemplateCode = Cut(content.Related?.TemplateCode, TemplateMaxLength),
            RelatedSeries = Cut(content.Related?.Series, SeriesMaxLength)?.ToUpperInvariant(),
            RelatedInvoiceNo = Cut(NormalizeInvoiceNo(content.Related?.InvoiceNo), InvoiceNoMaxLength),
            Issues = EInvoiceChecks.Evaluate(content),
        };

        var lineNo = 1;
        foreach (var line in content.Lines)
        {
            invoice._lines.Add(new EInvoiceLine(invoice.Id, lineNo++, line));
        }

        foreach (var tax in content.Taxes)
        {
            invoice._taxes.Add(new EInvoiceTax(invoice.Id, invoice._taxes.Count + 1, tax));
        }

        var search = Common.SearchText.Normalize($"{invoice.Series} {invoice.InvoiceNo} {invoice.PartyTaxCode} {invoice.PartyName}");
        invoice.SearchText = search.Length <= SearchTextMaxLength ? search : search[..SearchTextMaxLength];
        return invoice;
    }

    /// <summary>A later invoice replaces this one.</summary>
    public void MarkReplaced() => Issues |= EInvoiceIssues.Replaced;

    /// <summary>A later source reports something about this invoice (canceled, replaced).</summary>
    public void AddIssues(EInvoiceIssues issues) => Issues |= issues;

    /// <summary>Remembers where the invoice was read from; a poorer source never replaces a better one.</summary>
    public void NoteSource(EInvoiceSourceKind kind)
    {
        if (kind > SourceKind)
        {
            SourceKind = kind;
        }
    }

    public void Ignore() => Status = EInvoiceStatus.Ignored;

    public void Restore() => Status = EInvoiceStatus.New;

    internal static string? Cut(string? value, int maxLength)
    {
        var text = value?.Trim();
        return string.IsNullOrEmpty(text) ? null : text.Length <= maxLength ? text : text[..maxLength];
    }

    private static string Required(string? value, int maxLength, string label)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            throw new DomainException("einvoice.field_required", $"Hóa đơn thiếu {label}.");
        }

        return text.Length <= maxLength
            ? text
            : throw new DomainException("einvoice.field_too_long", $"Hóa đơn có {label} dài hơn {maxLength} ký tự.");
    }
}

public sealed class EInvoiceLine : Entity
{
    public const int CodeMaxLength = 100;
    public const int ItemNameMaxLength = 1000;
    public const int UnitMaxLength = 50;
    public const int VatRateMaxLength = 30;

    private EInvoiceLine()
    {
    }

    internal EInvoiceLine(Guid invoiceId, int lineNo, EInvoiceLineContent content)
    {
        EInvoiceId = invoiceId;
        LineNo = lineNo;
        Nature = content.Nature;
        SellerItemCode = EInvoice.Cut(content.SellerItemCode, CodeMaxLength);
        ItemName = EInvoice.Cut(content.ItemName, ItemNameMaxLength) ?? string.Empty;
        UnitName = EInvoice.Cut(content.UnitName, UnitMaxLength);
        Quantity = content.Quantity;
        UnitPrice = content.UnitPrice;
        DiscountRate = content.DiscountRate;
        DiscountAmount = content.DiscountAmount;
        Amount = content.Amount;
        VatRateText = EInvoice.Cut(content.VatRateText, VatRateMaxLength);
    }

    public Guid EInvoiceId { get; private set; }

    public int LineNo { get; private set; }

    public int? Nature { get; private set; }

    public string? SellerItemCode { get; private set; }

    public string ItemName { get; private set; } = string.Empty;

    public string? UnitName { get; private set; }

    public decimal? Quantity { get; private set; }

    public decimal? UnitPrice { get; private set; }

    public decimal? DiscountRate { get; private set; }

    public decimal DiscountAmount { get; private set; }

    /// <summary>Amount before tax as printed on the invoice (already net of the line discount).</summary>
    public decimal Amount { get; private set; }

    public string? VatRateText { get; private set; }
}

public sealed class EInvoiceTax : Entity
{
    private EInvoiceTax()
    {
    }

    internal EInvoiceTax(Guid invoiceId, int lineNo, EInvoiceTaxContent content)
    {
        EInvoiceId = invoiceId;
        LineNo = lineNo;
        VatRateText = EInvoice.Cut(content.VatRateText, EInvoiceLine.VatRateMaxLength) ?? string.Empty;
        Amount = content.Amount;
        TaxAmount = content.TaxAmount;
    }

    public Guid EInvoiceId { get; private set; }

    public int LineNo { get; private set; }

    public string VatRateText { get; private set; } = string.Empty;

    public decimal Amount { get; private set; }

    public decimal TaxAmount { get; private set; }
}

/// <summary>A file that came with the invoice, kept apart so lists do not load it (ADR-056, ADR-062).</summary>
public sealed class EInvoiceFile : Entity
{
    public const int KindMaxLength = 15;

    private EInvoiceFile()
    {
    }

    public EInvoiceFile(Guid invoiceId, string fileName, string sha256, byte[] content, EInvoiceSourceKind kind)
    {
        EInvoiceId = invoiceId;
        FileName = EInvoice.Cut(fileName, 260) ?? "invoice.xml";
        Sha256 = sha256;
        Content = content;
        Kind = kind;
    }

    public Guid EInvoiceId { get; private set; }

    public string FileName { get; private set; } = string.Empty;

    public string Sha256 { get; private set; } = string.Empty;

    public byte[] Content { get; private set; } = [];

    /// <summary>What the file is: the legal XML, the portal's detail JSON, or the workbook it was summarised from.</summary>
    public EInvoiceSourceKind Kind { get; private set; } = EInvoiceSourceKind.Xml;
}
