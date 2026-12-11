namespace SlineBook.Application.Portal;

/// <summary>Which list the portal is asked for.</summary>
public enum PortalInvoiceDirection
{
    Purchase = 1,
    Sale = 2,
}

/// <summary>
/// Which API of the portal holds the invoice: ordinary e-invoices live under <c>query</c>, those started at a cash
/// register (máy tính tiền) under <c>sco-query</c>. The list, the detail and the export must use the same one.
/// </summary>
public enum PortalInvoiceSubsystem
{
    Standard = 1,
    Pos = 2,
}

/// <summary>
/// One list request. <paramref name="ResultFilter"/> is the portal's "kết quả kiểm tra" (<c>ttxly</c>): 5 = the
/// authority gave the invoice a code, 6 = it accepted a code-less invoice, 8 = it accepted a cash-register invoice.
/// The purchase list requires one of them, which is why each filter is a separate run with its own CAPTCHA.
/// </summary>
public sealed record PortalInvoiceQuery(
    PortalInvoiceDirection Direction,
    PortalInvoiceSubsystem Subsystem,
    DateOnly From,
    DateOnly To,
    int? ResultFilter = null,
    string? State = null,
    int PageSize = 50);

/// <summary>One invoice as the list gives it: enough to fetch its detail and its original XML.</summary>
public sealed record PortalInvoiceHeader(
    string Id,
    string TemplateCode,
    string Series,
    string InvoiceNo,
    string SellerTaxCode,
    PortalInvoiceSubsystem Subsystem);

public sealed record PortalInvoicePage(IReadOnlyList<PortalInvoiceHeader> Invoices, string? NextState, int Total);

public enum PortalAuthFailure
{
    None = 0,
    BadPassword = 1,
    AccountLocked = 2,

    /// <summary>The portal rejected the answer it was given.</summary>
    Captcha = 3,

    /// <summary>The CAPTCHA image was downloaded but its characters could not be read.</summary>
    CaptchaUnreadable = 8,

    /// <summary>The CAPTCHA image could not be downloaded, so there is nothing to type.</summary>
    CaptchaUnavailable = 4,

    /// <summary>The user gave up at the typing dialog.</summary>
    CaptchaCancelled = 5,
    Network = 6,
    Unexpected = 7,
}

public sealed record PortalAuthOutcome(bool Success, string Token, DateTimeOffset? ExpiresAt, PortalAuthFailure Failure, string? Message)
{
    public static PortalAuthOutcome Ok(string token, int expiresInSeconds) => new(
        true, token, DateTimeOffset.UtcNow.AddSeconds(expiresInSeconds), PortalAuthFailure.None, null);

    public static PortalAuthOutcome Fail(PortalAuthFailure failure, string? message) =>
        new(false, string.Empty, null, failure, message);
}

public enum PortalQueryFailure
{
    None = 0,
    Unauthorized = 1,

    /// <summary>The portal allows a shorter date range than asked for; <see cref="PortalQueryOutcome.LimitDays"/> says how short.</summary>
    DayLimit = 2,
    Captcha = 3,
    CaptchaUnavailable = 4,
    CaptchaCancelled = 5,
    Network = 6,
    Unexpected = 7,
}

public sealed record PortalQueryOutcome(
    bool Success,
    PortalInvoicePage? Page,
    PortalQueryFailure Failure,
    string? Message,
    int? LimitDays = null)
{
    public static PortalQueryOutcome Ok(PortalInvoicePage page) => new(true, page, PortalQueryFailure.None, null);

    public static PortalQueryOutcome Fail(PortalQueryFailure failure, string? message, int? limitDays = null) =>
        new(false, null, failure, message, limitDays);
}

public enum PortalDetailFailure
{
    None = 0,
    Unauthorized = 1,

    /// <summary>The portal refuses to show this invoice to the account.</summary>
    AccessDenied = 2,
    Network = 3,
    Unexpected = 4,
}

public sealed record PortalDetailOutcome(
    bool Success,
    byte[]? Json,
    PortalDetailFailure Failure,
    string? Message,
    int? HttpStatus = null,
    string? Detail = null)
{
    public static PortalDetailOutcome Ok(byte[] json) => new(true, json, PortalDetailFailure.None, null);

    public static PortalDetailOutcome Fail(PortalDetailFailure failure, string? message, int? httpStatus = null, string? detail = null) =>
        new(false, null, failure, message, httpStatus, detail);
}

public enum PortalXmlFailure
{
    None = 0,
    Unauthorized = 1,

    /// <summary>The portal keeps no original XML for this invoice. Not an error: many sellers never filed one.</summary>
    NotAvailable = 2,
    RateLimited = 3,
    Network = 4,
    Unexpected = 5,
}

/// <summary>The original XML of one invoice, alone or inside the ZIP the portal returns.</summary>
public sealed record PortalXmlOutcome(
    bool Success,
    byte[]? Content,
    bool IsZip,
    PortalXmlFailure Failure,
    string? Message,
    int? HttpStatus = null,
    string? Detail = null)
{
    public static PortalXmlOutcome Ok(byte[] content, bool isZip) =>
        new(true, content, isZip, PortalXmlFailure.None, null);

    public static PortalXmlOutcome Fail(
        PortalXmlFailure failure,
        string? message,
        int? httpStatus = null,
        bool isZip = false,
        byte[]? content = null,
        string? detail = null) =>
        new(false, content, isZip, failure, message, httpStatus, detail);
}
