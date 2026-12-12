using SlineBook.Domain.Common;

namespace SlineBook.Domain.EInvoices;

/// <summary>
/// An invoice the portal listed but whose detail or original XML could not be downloaded (rate limit, server error,
/// lost session). It keeps what is needed to ask the portal again without searching the lists, so a retry costs one
/// sign-in and one request per invoice instead of a whole fetch (ADR-062).
/// <para>
/// One row per invoice: <see cref="NeedsDetail"/> says the detail JSON is still missing, <see cref="NeedsXml"/> says
/// the original XML is. Both false never happens — the row is deleted instead.
/// </para>
/// </summary>
public sealed class PortalPendingInvoice : Entity
{
    public const int ErrorMaxLength = 2000;
    public const int TaxCodeMaxLength = EInvoice.TaxCodeMaxLength;
    public const int TemplateMaxLength = EInvoice.TemplateMaxLength;
    public const int SeriesMaxLength = EInvoice.SeriesMaxLength;
    public const int InvoiceNoMaxLength = EInvoice.InvoiceNoMaxLength;

    private PortalPendingInvoice()
    {
    }

    public PortalPendingInvoice(
        EInvoiceDirection direction,
        bool isCashRegister,
        string sellerTaxCode,
        string templateCode,
        string series,
        string invoiceNo,
        bool needsDetail,
        bool needsXml,
        string? error,
        int? status,
        DateTimeOffset at)
    {
        Direction = direction;
        IsCashRegister = isCashRegister;
        SellerTaxCode = Required(EInvoice.NormalizeTaxCode(sellerTaxCode), TaxCodeMaxLength);
        TemplateCode = Required(templateCode, TemplateMaxLength);
        Series = Required(series, SeriesMaxLength).ToUpperInvariant();
        InvoiceNo = Required(EInvoice.NormalizeInvoiceNo(invoiceNo), InvoiceNoMaxLength);
        NeedsDetail = needsDetail;
        NeedsXml = needsXml;
        Attempts = 1;
        LastError = Optional(error, ErrorMaxLength);
        LastStatus = status;
        FirstFailedAt = at;
        LastFailedAt = at;
    }

    public EInvoiceDirection Direction { get; private set; }

    /// <summary>Cash-register invoices live under the <c>sco-query</c> API; the retry must use the same one.</summary>
    public bool IsCashRegister { get; private set; }

    public string SellerTaxCode { get; private set; } = string.Empty;

    public string TemplateCode { get; private set; } = string.Empty;

    public string Series { get; private set; } = string.Empty;

    public string InvoiceNo { get; private set; } = string.Empty;

    public bool NeedsDetail { get; private set; }

    public bool NeedsXml { get; private set; }

    public int Attempts { get; private set; }

    public string? LastError { get; private set; }

    public int? LastStatus { get; private set; }

    public DateTimeOffset FirstFailedAt { get; private set; }

    public DateTimeOffset LastFailedAt { get; private set; }

    /// <summary>Counts one more failure and records what is still missing.</summary>
    public void FailedAgain(bool needsDetail, bool needsXml, string? error, int? status, DateTimeOffset at)
    {
        NeedsDetail |= needsDetail;
        NeedsXml |= needsXml;
        Attempts++;
        LastError = Optional(error, ErrorMaxLength);
        LastStatus = status;
        LastFailedAt = at;
    }

    /// <summary>Marks the detail as taken; the caller deletes the row when nothing is missing any more.</summary>
    public void DetailTaken() => NeedsDetail = false;

    /// <summary>Marks the original XML as taken (or as not available on the portal).</summary>
    public void XmlTaken() => NeedsXml = false;

    public bool IsResolved => !NeedsDetail && !NeedsXml;

    private static string Required(string? value, int maxLength)
    {
        var text = value?.Trim() ?? string.Empty;
        return text.Length <= maxLength ? text : text[..maxLength];
    }

    private static string? Optional(string? value, int maxLength)
    {
        var text = value?.Trim();
        return string.IsNullOrEmpty(text) ? null : text.Length <= maxLength ? text : text[..maxLength];
    }
}
