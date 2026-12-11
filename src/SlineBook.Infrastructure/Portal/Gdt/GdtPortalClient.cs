using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using SlineBook.Application.Portal;

namespace SlineBook.Infrastructure.Portal.Gdt;

/// <summary>
/// Talks to hoadondientu.gdt.gov.vn: signs in with a CAPTCHA, lists invoices, and fetches the detail JSON and the
/// original XML. Ported from SlineEtax (ADR-062) and trimmed to what SlineBook needs: no PDF, no local invoice store.
/// <para>
/// One instance is one session: it owns the cookies of one company, so a fetch must create its own and dispose it.
/// A shared client would leak one company's session into another's.
/// </para>
/// </summary>
public sealed partial class GdtPortalClient : IDisposable
{
    public const string DefaultBaseAddress = "https://hoadondientu.gdt.gov.vn";

    /// <summary>Automatic CAPTCHA answers before the user is asked to type one.</summary>
    public const int MaxAutomaticCaptchaAttempts = 3;

    /// <summary>Typed CAPTCHA answers before the run stops.</summary>
    public const int MaxTypedCaptchaAttempts = 5;

    /// <summary>The portal says the request needs a CAPTCHA, or that the one sent was wrong, with these words.</summary>
    private static readonly string[] CaptchaHints =
    [
        "hanh vi khong hop le",
        "hành vi không hợp lệ",
        "ckey",
        "cvalue",
        "mã xác thực",
        "mã xác nhận",
        "captcha",
        "mã kiểm tra",
    ];

    /// <summary>Words that, next to "hồ sơ gốc" or "xml", mean the portal has nothing to give.</summary>
    private static readonly string[] NoSourceRecordMarkers =
    [
        "không tồn tại", "không có", "không tìm thấy", "chưa có", "không lưu",
        "not found", "not exist", "does not exist", "no record",
    ];

    private readonly HttpClient _http;
    private readonly IPortalCaptchaSolver _solver;
    private readonly PortalRequestPacer _pacer;
    private readonly ICaptchaAnswerPrompter? _prompter;
    private readonly ILogger<GdtPortalClient>? _logger;
    private bool _typedCaptcha;
    private PortalCaptchaAskReason _askReason = PortalCaptchaAskReason.Rejected;

    /// <param name="handler">Testing seam: the transport to use instead of a real one; this client owns it.</param>
    public GdtPortalClient(
        IPortalCaptchaSolver solver,
        HttpMessageHandler? handler = null,
        PortalRequestPacer? pacer = null,
        ICaptchaAnswerPrompter? prompter = null,
        ILogger<GdtPortalClient>? logger = null)
    {
        _solver = solver ?? throw new ArgumentNullException(nameof(solver));
        _http = CreateHttpClient(handler);
        _pacer = pacer ?? PortalRequestPacer.Shared;
        _prompter = prompter;
        _logger = logger;
    }

    /// <summary>A browser-like client with its own cookie jar and 60 second timeout, as the portal expects.</summary>
    private static HttpClient CreateHttpClient(HttpMessageHandler? handler)
    {
        handler ??= new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
            UseCookies = true,
            CookieContainer = new CookieContainer(),
        };

        var client = new HttpClient(handler, disposeHandler: true)
        {
            BaseAddress = new Uri(DefaultBaseAddress),
            Timeout = TimeSpan.FromSeconds(60),
        };

        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Referer", DefaultBaseAddress + "/");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Origin", DefaultBaseAddress);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "vi-VN,vi;q=0.9,en-US;q=0.8,en;q=0.7");
        return client;
    }

    /// <summary>
    /// Signs in. A wrong password or a locked account stops the run at once and never asks for a CAPTCHA; only a
    /// CAPTCHA the portal rejects (or one that cannot be read) leads to the typing dialog, after three attempts.
    /// </summary>
    public async Task<PortalAuthOutcome> AuthenticateAsync(string username, string password, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            return PortalAuthOutcome.Fail(PortalAuthFailure.BadPassword, PortalTexts.LoginFailed);
        }

        var automatic = 0;
        var typed = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var answer = await AnswerCaptchaAsync("login", cancellationToken);
            if (!answer.Ok)
            {
                if (IsFinal(answer.Failure))
                {
                    return PortalAuthOutcome.Fail(answer.Failure, answer.Message);
                }

                if (!CountCaptchaFailure(ref automatic, ref typed, answer.Typed, answer.Failure))
                {
                    return PortalAuthOutcome.Fail(PortalAuthFailure.Captcha, PortalTexts.TooManyCaptchaAttempts);
                }

                continue;
            }

            var payload = new { username = username.Trim(), password, cvalue = answer.Value, ckey = answer.Key };
            var (status, body) = await SendAsync(HttpMethod.Post, "/api/security-taxpayer/authenticate", payload, null, "login", cancellationToken);
            if (status is null)
            {
                return PortalAuthOutcome.Fail(PortalAuthFailure.Network, PortalTexts.PortalUnreachable);
            }

            var text = Encoding.UTF8.GetString(body);
            if (TryReadToken(text, out var token, out var expiresInSeconds))
            {
                _logger?.LogInformation("Signed in to the e-invoice portal; the session lasts {Seconds} seconds.", expiresInSeconds);
                return PortalAuthOutcome.Ok(token, expiresInSeconds);
            }

            var (failure, message) = ClassifyLoginFailure(status.Value, text);
            if (failure == PortalAuthFailure.BadPassword || failure == PortalAuthFailure.AccountLocked)
            {
                _logger?.LogWarning("The e-invoice portal refused the account: {Failure}.", failure);
                return PortalAuthOutcome.Fail(failure, message);
            }

            if (failure != PortalAuthFailure.Captcha)
            {
                return PortalAuthOutcome.Fail(failure, message);
            }

            if (!CountCaptchaFailure(ref automatic, ref typed, answer.Typed, failure))
            {
                return PortalAuthOutcome.Fail(PortalAuthFailure.Captcha, PortalTexts.TooManyCaptchaAttempts);
            }
        }
    }

    /// <summary>One page of one list. Every attempt takes a fresh CAPTCHA, because the portal consumes each one.</summary>
    public async Task<PortalQueryOutcome> QueryAsync(
        PortalInvoiceQuery query,
        string token,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (string.IsNullOrWhiteSpace(token))
        {
            return PortalQueryOutcome.Fail(PortalQueryFailure.Unauthorized, PortalTexts.SessionExpired);
        }

        var path = $"/api/{SubsystemName(query.Subsystem)}/invoices/"
            + (query.Direction == PortalInvoiceDirection.Purchase ? "purchase" : "sold");
        var automatic = 0;
        var typed = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var answer = await AnswerCaptchaAsync("search", cancellationToken);
            if (!answer.Ok)
            {
                if (IsFinal(answer.Failure))
                {
                    return PortalQueryOutcome.Fail(answer.Failure == PortalAuthFailure.CaptchaCancelled
                        ? PortalQueryFailure.CaptchaCancelled
                        : PortalQueryFailure.CaptchaUnavailable, answer.Message);
                }

                if (!CountCaptchaFailure(ref automatic, ref typed, answer.Typed, answer.Failure))
                {
                    return PortalQueryOutcome.Fail(PortalQueryFailure.Captcha, PortalTexts.TooManyCaptchaAttempts);
                }

                continue;
            }

            var (status, body) = await SendAsync(
                HttpMethod.Get, BuildQueryUrl(path, query, answer), null, token, "search", cancellationToken);
            if (status is null)
            {
                return PortalQueryOutcome.Fail(PortalQueryFailure.Network, PortalTexts.PortalUnreachable);
            }

            if (status == (int)HttpStatusCode.Unauthorized)
            {
                return PortalQueryOutcome.Fail(PortalQueryFailure.Unauthorized, PortalTexts.SessionExpired);
            }

            var text = Encoding.UTF8.GetString(body);
            if (ExtractDayLimit(text) is { } limitDays)
            {
                _logger?.LogWarning("The portal allows only {Days} days per search.", limitDays);
                return PortalQueryOutcome.Fail(PortalQueryFailure.DayLimit, PortalTexts.QueryFailed, limitDays);
            }

            if (NeedsCaptcha(text))
            {
                if (!CountCaptchaFailure(ref automatic, ref typed, answer.Typed, PortalAuthFailure.Captcha))
                {
                    return PortalQueryOutcome.Fail(PortalQueryFailure.Captcha, PortalTexts.TooManyCaptchaAttempts);
                }

                continue;
            }

            if (status != (int)HttpStatusCode.OK)
            {
                return PortalQueryOutcome.Fail(PortalQueryFailure.Unexpected, PortalTexts.QueryFailed);
            }

            return ParsePage(text, query.Subsystem) is { } page
                ? PortalQueryOutcome.Ok(page)
                : PortalQueryOutcome.Fail(PortalQueryFailure.Unexpected, PortalTexts.QueryFailed);
        }
    }

    /// <summary>The detail JSON of one invoice, kept byte for byte as the portal sent it.</summary>
    public async Task<PortalDetailOutcome> GetDetailAsync(
        PortalInvoiceHeader invoice,
        string token,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        if (string.IsNullOrWhiteSpace(token))
        {
            return PortalDetailOutcome.Fail(PortalDetailFailure.Unauthorized, PortalTexts.SessionExpired);
        }

        var url = $"/api/{SubsystemName(invoice.Subsystem)}/invoices/detail"
            + $"?nbmst={Uri.EscapeDataString(invoice.SellerTaxCode)}"
            + $"&khhdon={Uri.EscapeDataString(invoice.Series)}"
            + $"&shdon={Uri.EscapeDataString(invoice.InvoiceNo)}"
            + $"&khmshdon={Uri.EscapeDataString(invoice.TemplateCode)}";

        var (status, body) = await SendAsync(HttpMethod.Get, url, null, token, "detail", cancellationToken);
        if (status is null)
        {
            return PortalDetailOutcome.Fail(PortalDetailFailure.Network, PortalTexts.PortalUnreachable);
        }

        if (status == (int)HttpStatusCode.Unauthorized)
        {
            return PortalDetailOutcome.Fail(PortalDetailFailure.Unauthorized, PortalTexts.SessionExpired);
        }

        if (status != (int)HttpStatusCode.OK)
        {
            var text = Encoding.UTF8.GetString(body);
            var detail = Truncate(text, 300);
            return text.Contains("Không có quyền xem hóa đơn này", StringComparison.Ordinal)
                ? PortalDetailOutcome.Fail(PortalDetailFailure.AccessDenied, PortalTexts.NoInvoiceAccess, status, detail)
                : PortalDetailOutcome.Fail(PortalDetailFailure.Unexpected, PortalTexts.DetailFailed, status, detail);
        }

        return PortalDetailOutcome.Ok(body);
    }

    /// <summary>
    /// The original XML of one invoice. The portal answers with the file itself, a ZIP around it, an empty body, or
    /// HTTP 500 saying it keeps no source record — the last two mean "no XML", not a failure (ADR-062).
    /// </summary>
    public async Task<PortalXmlOutcome> GetOriginalXmlAsync(
        PortalInvoiceHeader invoice,
        string token,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        if (string.IsNullOrWhiteSpace(token))
        {
            return PortalXmlOutcome.Fail(PortalXmlFailure.Unauthorized, PortalTexts.SessionExpired);
        }

        var url = $"/api/{SubsystemName(invoice.Subsystem)}/invoices/export-xml"
            + $"?nbmst={Uri.EscapeDataString(invoice.SellerTaxCode)}"
            + $"&khhdon={Uri.EscapeDataString(invoice.Series)}"
            + $"&shdon={Uri.EscapeDataString(invoice.InvoiceNo)}"
            + $"&khmshdon={Uri.EscapeDataString(invoice.TemplateCode)}";

        var (status, body) = await SendAsync(HttpMethod.Get, url, null, token, "xml", cancellationToken);
        if (status is null)
        {
            return PortalXmlOutcome.Fail(PortalXmlFailure.Network, PortalTexts.PortalUnreachable);
        }

        if (status is (int)HttpStatusCode.Unauthorized or (int)HttpStatusCode.Forbidden)
        {
            return PortalXmlOutcome.Fail(PortalXmlFailure.Unauthorized, PortalTexts.SessionExpired, status);
        }

        if (status == (int)HttpStatusCode.TooManyRequests)
        {
            return PortalXmlOutcome.Fail(PortalXmlFailure.RateLimited, PortalTexts.PortalBusy, status);
        }

        if (body.Length == 0)
        {
            return PortalXmlOutcome.Fail(PortalXmlFailure.NotAvailable, PortalTexts.NoOriginalXml, status);
        }

        var isZip = body.Length >= 2 && body[0] == (byte)'P' && body[1] == (byte)'K';
        if (isZip)
        {
            return ZipHasXml(body)
                ? PortalXmlOutcome.Ok(body, isZip: true)
                : PortalXmlOutcome.Fail(PortalXmlFailure.NotAvailable, PortalTexts.NoOriginalXml, status, isZip: true, content: body);
        }

        var text = Encoding.UTF8.GetString(body);
        if (text.TrimStart().StartsWith('<'))
        {
            return PortalXmlOutcome.Ok(body, isZip: false);
        }

        return LooksLikeNoSourceRecord(text)
            ? PortalXmlOutcome.Fail(PortalXmlFailure.NotAvailable, PortalTexts.NoOriginalXml, status)
            : PortalXmlOutcome.Fail(PortalXmlFailure.Unexpected, PortalTexts.ExportFailed, status, detail: Truncate(text, 300));
    }

    public void Dispose() => _http.Dispose();

    /// <summary>Failures that end the run at once: there is nothing to type and no point retrying.</summary>
    private static bool IsFinal(PortalAuthFailure failure) =>
        failure is PortalAuthFailure.CaptchaUnavailable or PortalAuthFailure.CaptchaCancelled;

    /// <summary>
    /// Counts one CAPTCHA failure. Three automatic failures switch the session to typed answers; five typed ones end
    /// it. Returns false when the run must stop.
    /// </summary>
    private bool CountCaptchaFailure(ref int automatic, ref int typed, bool usedTyped, PortalAuthFailure failure)
    {
        if (usedTyped)
        {
            return ++typed < MaxTypedCaptchaAttempts;
        }

        if (++automatic < MaxAutomaticCaptchaAttempts)
        {
            return true;
        }

        if (!_typedCaptcha)
        {
            _typedCaptcha = true;
            _askReason = failure == PortalAuthFailure.CaptchaUnreadable
                ? PortalCaptchaAskReason.NotRecognised
                : PortalCaptchaAskReason.Rejected;
            _logger?.LogInformation("The automatic CAPTCHA reader failed {Count} times; the user is asked to type one.", automatic);
        }

        return true;
    }

    private async Task<CaptchaAnswer> AnswerCaptchaAsync(string purpose, CancellationToken cancellationToken)
    {
        if (_typedCaptcha && _prompter is null)
        {
            _logger?.LogWarning("The CAPTCHA must be typed but no dialog is available.");
            return new CaptchaAnswer(false, string.Empty, string.Empty, true, PortalAuthFailure.Captcha, PortalTexts.TooManyCaptchaAttempts);
        }

        if (await FetchCaptchaAsync(purpose, cancellationToken) is not { } challenge)
        {
            return new CaptchaAnswer(false, string.Empty, string.Empty, _typedCaptcha, PortalAuthFailure.CaptchaUnavailable, PortalTexts.CaptchaUnavailable);
        }

        if (_typedCaptcha)
        {
            var typed = await _prompter!.AskAsync(
                new PortalCaptchaChallenge(challenge.Key, challenge.Svg), _askReason, cancellationToken);
            return string.IsNullOrWhiteSpace(typed)
                ? new CaptchaAnswer(false, challenge.Key, string.Empty, true, PortalAuthFailure.CaptchaCancelled, PortalTexts.CaptchaCancelled)
                : new CaptchaAnswer(true, challenge.Key, typed.Trim(), true, PortalAuthFailure.None, null);
        }

        var solved = _solver.Solve(challenge.Svg);
        if (solved.IsFailure)
        {
            _logger?.LogDebug("A portal CAPTCHA could not be read; asking for another one.");
            return new CaptchaAnswer(false, challenge.Key, string.Empty, false, PortalAuthFailure.CaptchaUnreadable, solved.Error!.Message);
        }

        return new CaptchaAnswer(true, challenge.Key, solved.Value, false, PortalAuthFailure.None, null);
    }

    private async Task<(string Key, string Svg)?> FetchCaptchaAsync(string purpose, CancellationToken cancellationToken)
    {
        var (status, body) = await SendAsync(HttpMethod.Get, "/api/captcha", null, null, purpose + "-captcha", cancellationToken);
        if (status != (int)HttpStatusCode.OK || body.Length == 0)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            var key = ReadString(root, "key");
            var svg = ReadString(root, "content") ?? ReadString(root, "svg");
            return string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(svg) ? null : (key, svg);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<(int? Status, byte[] Body)> SendAsync(
        HttpMethod method,
        string url,
        object? payload,
        string? token,
        string purpose,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await _pacer.SendAsync(
                async paced =>
                {
                    using var request = new HttpRequestMessage(method, url);
                    if (token is not null)
                    {
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    }

                    request.Headers.TryAddWithoutValidation("request-id", Guid.NewGuid().ToString());
                    if (payload is not null)
                    {
                        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
                    }

                    return await _http.SendAsync(request, paced);
                },
                cancellationToken);

            using (response)
            {
                var body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
                _logger?.LogDebug("Portal {Purpose} answered {Status} with {Bytes} bytes.", purpose, (int)response.StatusCode, body.Length);
                return ((int)response.StatusCode, body);
            }
        }
        catch (HttpRequestException ex)
        {
            _logger?.LogWarning(ex, "Portal {Purpose} request failed.", purpose);
            return (null, []);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger?.LogWarning("Portal {Purpose} request timed out.", purpose);
            return (null, []);
        }
    }

    private static string BuildQueryUrl(string path, PortalInvoiceQuery query, CaptchaAnswer answer)
    {
        // The portal's filter language wants dd/MM/yyyyTHH:mm:ss; an ISO date is refused with HTTP 400.
        var from = query.From.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var to = query.To.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var search = $"tdlap=ge={from}T00:00:00;tdlap=le={to}T23:59:59";
        if (query.ResultFilter is int filter)
        {
            search += $";ttxly=={filter.ToString(CultureInfo.InvariantCulture)}";
        }

        var parts = new List<string>
        {
            "sort=tdlap:desc",
            $"size={Math.Clamp(query.PageSize, 1, 100).ToString(CultureInfo.InvariantCulture)}",
            $"search={search}",
        };

        if (!string.IsNullOrWhiteSpace(query.State))
        {
            parts.Add($"state={Uri.EscapeDataString(query.State)}");
        }

        parts.Add($"ckey={Uri.EscapeDataString(answer.Key)}");
        parts.Add($"cvalue={Uri.EscapeDataString(answer.Value)}");
        return $"{path}?{string.Join("&", parts)}";
    }

    private static PortalInvoicePage? ParsePage(string body, PortalInvoiceSubsystem subsystem)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            var invoices = new List<PortalInvoiceHeader>();
            if (Find(root, "datas") is { ValueKind: JsonValueKind.Array } datas)
            {
                foreach (var item in datas.EnumerateArray())
                {
                    var id = ReadString(item, "id");
                    if (string.IsNullOrWhiteSpace(id))
                    {
                        continue;
                    }

                    invoices.Add(new PortalInvoiceHeader(
                        id,
                        ReadString(item, "khmshdon") ?? string.Empty,
                        ReadString(item, "khhdon") ?? string.Empty,
                        ReadString(item, "shdon") ?? string.Empty,
                        ReadString(item, "nbmst") ?? string.Empty,
                        subsystem));
                }
            }

            var state = ReadString(root, "state");
            var total = ReadNumber(root, "total") is { } value ? (int)value : 0;
            return new PortalInvoicePage(invoices, string.IsNullOrWhiteSpace(state) ? null : state, total);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static (PortalAuthFailure Failure, string Message) ClassifyLoginFailure(int status, string body)
    {
        var code = string.Empty;
        var error = string.Empty;
        var message = string.Empty;
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            code = ReadString(root, "code") ?? string.Empty;
            error = ReadString(root, "error") ?? string.Empty;
            message = ReadString(root, "message") ?? string.Empty;
        }
        catch (JsonException)
        {
            // Not JSON: the status and the words below are all there is to go on.
        }

        if (string.Equals(code, "bad_pw", StringComparison.OrdinalIgnoreCase)
            || string.Equals(error, "BadCredentials", StringComparison.OrdinalIgnoreCase)
            || (message.Contains("mật khẩu", StringComparison.OrdinalIgnoreCase)
                && message.Contains("không", StringComparison.OrdinalIgnoreCase)))
        {
            return (PortalAuthFailure.BadPassword, PortalTexts.LoginFailed);
        }

        if (string.Equals(code, "locked", StringComparison.OrdinalIgnoreCase)
            || string.Equals(error, "AccountLocked", StringComparison.OrdinalIgnoreCase)
            || message.Contains("bị khoá", StringComparison.OrdinalIgnoreCase)
            || message.Contains("bị khóa", StringComparison.OrdinalIgnoreCase))
        {
            return (PortalAuthFailure.AccountLocked, PortalTexts.AccountLocked);
        }

        if (status == 999
            || string.Equals(code, "captcha", StringComparison.OrdinalIgnoreCase)
            || string.Equals(error, "InvalidCaptcha", StringComparison.OrdinalIgnoreCase)
            || NeedsCaptcha(message))
        {
            return (PortalAuthFailure.Captcha, message);
        }

        return (PortalAuthFailure.Unexpected, message.Length > 0 ? message : $"Cổng thuế trả về HTTP {status}.");
    }

    private static bool TryReadToken(string body, out string token, out int expiresInSeconds)
    {
        token = string.Empty;
        expiresInSeconds = 3600;
        if (string.IsNullOrWhiteSpace(body))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            token = (ReadString(root, "token") ?? ReadString(root, "access_token") ?? string.Empty).Trim();
            if (int.TryParse(ReadString(root, "expires_in") ?? ReadString(root, "expiresIn"),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds) && seconds > 0)
            {
                expiresInSeconds = seconds;
            }

            return token.Length > 0;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool NeedsCaptcha(string body) =>
        CaptchaHints.Any(hint => body.Contains(hint, StringComparison.OrdinalIgnoreCase));

    private static int? ExtractDayLimit(string body)
    {
        var match = DayLimit().Match(body);
        return match.Success
            && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var days)
            && days > 0
                ? days
                : null;
    }

    private static string SubsystemName(PortalInvoiceSubsystem subsystem) =>
        subsystem == PortalInvoiceSubsystem.Pos ? "sco-query" : "query";

    private static JsonElement? Find(JsonElement element, string name)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        return null;
    }

    private static string? ReadString(JsonElement element, string name)
    {
        if (Find(element, name) is not { } value)
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString()?.Trim(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
    }

    private static decimal? ReadNumber(JsonElement element, string name) =>
        Find(element, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetDecimal(out var number)
            ? number
            : null;

    /// <summary>The portal's wording when it holds no source record for the invoice.</summary>
    private static bool LooksLikeNoSourceRecord(string body)
    {
        var text = body.ToLowerInvariant();
        if (text.Contains("hồ sơ gốc", StringComparison.Ordinal)
            && NoSourceRecordMarkers.Any(marker => text.Contains(marker, StringComparison.Ordinal)))
        {
            return true;
        }

        return text.Contains("xml", StringComparison.Ordinal)
            && NoSourceRecordMarkers.Any(marker => text.Contains(marker, StringComparison.Ordinal));
    }

    private static bool ZipHasXml(byte[] zip)
    {
        try
        {
            using var stream = new MemoryStream(zip);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            return archive.Entries.Any(entry => entry.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength] + "…";

    [GeneratedRegex(@"(?:lớn hơn|vượt quá|không quá|tối đa)\s*(?:là\s*)?(\d+)\s*ngày", RegexOptions.IgnoreCase)]
    private static partial Regex DayLimit();

    private sealed record CaptchaAnswer(bool Ok, string Key, string Value, bool Typed, PortalAuthFailure Failure, string? Message);
}
