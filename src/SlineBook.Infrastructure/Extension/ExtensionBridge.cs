using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SlineBook.Application.Abstractions;

namespace SlineBook.Infrastructure.Extension;

/// <summary>
/// HTTP listener on localhost for the Chrome extension (ADR-065). The prefix is bound to the host name "localhost", so
/// nothing outside this computer reaches it. A web page cannot use it: requests must come from an extension origin and
/// carry the connection code. The code and the request bodies are never logged.
/// </summary>
public sealed class ExtensionBridge : IExtensionBridge, IDisposable
{
    public const int DefaultPort = 47821;
    public const string CodeHeader = "X-SlineBook-Code";
    private const int MaxBody = 8 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly ILogger<ExtensionBridge> _logger;
    private readonly string _settingsFile;
    private readonly int _port;
    private readonly Lock _gate = new();
    private Settings _settings;
    private HttpListener? _listener;
    private IExtensionBridgeHost? _host;

    public ExtensionBridge(ILogger<ExtensionBridge> logger)
        : this(logger, Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SlineBook", "extension.json"), DefaultPort)
    {
    }

    public ExtensionBridge(ILogger<ExtensionBridge> logger, string settingsFile, int port)
    {
        _logger = logger;
        _settingsFile = settingsFile;
        _port = port;
        _settings = Load();
    }

    public bool Enabled => _settings.Enabled;

    public bool IsListening => _listener?.IsListening == true;

    public string Code => _settings.Code;

    public string? Error { get; private set; }

    public void Start(IExtensionBridgeHost host)
    {
        _host = host;
        if (Enabled)
        {
            Listen();
        }
    }

    public void SetEnabled(bool enabled)
    {
        Save(_settings with { Enabled = enabled });
        if (enabled)
        {
            Listen();
        }
        else
        {
            Close();
        }
    }

    public void NewCode() => Save(_settings with { Code = CreateCode() });

    public void Dispose() => Close();

    private void Listen()
    {
        lock (_gate)
        {
            if (_listener is not null || _host is null)
            {
                return;
            }

            var listener = new HttpListener();
            listener.Prefixes.Add($"http://localhost:{_port}/");
            try
            {
                listener.Start();
            }
            catch (HttpListenerException ex)
            {
                _logger.LogWarning(ex, "Could not listen for the extension on port {Port}", _port);
                Error = ex.Message;
                listener.Close();
                return;
            }

            Error = null;
            _listener = listener;
            _ = AcceptAsync(listener);
        }
    }

    private void Close()
    {
        lock (_gate)
        {
            _listener?.Close();
            _listener = null;
            Error = null;
        }
    }

    /// <summary>One request at a time: two sends of the same invoice must not import it side by side.</summary>
    private async Task AcceptAsync(HttpListener listener)
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }

            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                await HandleAsync(context, timeout.Token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "A request of the extension failed");
                await ReplyAsync(context, HttpStatusCode.InternalServerError, new(false, "SlineBook gặp lỗi khi nhận dữ liệu.")).ConfigureAwait(false);
            }
        }
    }

    private async Task HandleAsync(HttpListenerContext context, CancellationToken cancellationToken)
    {
        var request = context.Request;
        var origin = request.Headers["Origin"];
        if (origin is not null && !origin.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase))
        {
            await ReplyAsync(context, HttpStatusCode.Forbidden, new(false, "Không được phép.")).ConfigureAwait(false);
            return;
        }

        if (!CodeMatches(request.Headers[CodeHeader]))
        {
            await ReplyAsync(context, HttpStatusCode.Unauthorized, new(false, "Mã kết nối không đúng. Lấy mã trong SlineBook, mục Kết nối với browser.")).ConfigureAwait(false);
            return;
        }

        var path = request.Url?.AbsolutePath.TrimEnd('/');
        if (request.HttpMethod == "POST" && path == "/ping")
        {
            await ReplyAsync(context, HttpStatusCode.OK, await _host!.PingAsync(cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
            return;
        }

        if (request.HttpMethod != "POST" || path != "/invoices")
        {
            await ReplyAsync(context, HttpStatusCode.NotFound, new(false, "Không có chức năng này.")).ConfigureAwait(false);
            return;
        }

        if (await ReadInvoiceAsync(request, cancellationToken).ConfigureAwait(false) is not { } invoice)
        {
            await ReplyAsync(context, HttpStatusCode.BadRequest, new(false, "Dữ liệu gửi sang không đọc được.")).ConfigureAwait(false);
            return;
        }

        await ReplyAsync(context, HttpStatusCode.OK, await _host!.ReceiveAsync(invoice, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
    }

    private static async Task<ExtensionInvoice?> ReadInvoiceAsync(HttpListenerRequest request, CancellationToken cancellationToken)
    {
        using var body = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await request.InputStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (body.Length + read > MaxBody)
            {
                return null;
            }

            body.Write(buffer, 0, read);
        }

        try
        {
            var sent = JsonSerializer.Deserialize<SentInvoice>(body.ToArray(), Json);
            return string.IsNullOrWhiteSpace(sent?.Detail)
                ? null
                : new ExtensionInvoice(
                    Encoding.UTF8.GetBytes(sent.Detail),
                    string.IsNullOrEmpty(sent.Xml) ? null : Convert.FromBase64String(sent.Xml),
                    sent.XmlIsZip,
                    sent.OpenVoucher);
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            return null;
        }
    }

    private static async Task ReplyAsync(HttpListenerContext context, HttpStatusCode status, ExtensionReply reply)
    {
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(reply, Json);
            context.Response.StatusCode = (int)status;
            context.Response.ContentType = "application/json; charset=utf-8";
            context.Response.ContentLength64 = bytes.Length;
            await context.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
            context.Response.Close();
        }
        catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
        {
            // The browser went away; nothing to answer.
        }
    }

    private bool CodeMatches(string? sent) =>
        sent is not null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(sent.Trim()), Encoding.UTF8.GetBytes(Code));

    private static string CreateCode() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    private Settings Load()
    {
        try
        {
            if (File.Exists(_settingsFile)
                && JsonSerializer.Deserialize<Settings>(File.ReadAllText(_settingsFile), Json) is { Code.Length: > 0 } saved)
            {
                return saved;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Could not read the extension settings");
        }

        return new Settings(false, CreateCode());
    }

    private void Save(Settings settings)
    {
        _settings = settings;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_settingsFile)!);
            File.WriteAllText(_settingsFile, JsonSerializer.Serialize(settings, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Could not save the extension settings");
        }
    }

    private sealed record Settings(bool Enabled, string Code);

    private sealed record SentInvoice(string? Detail, string? Xml, bool XmlIsZip, bool OpenVoucher);
}
