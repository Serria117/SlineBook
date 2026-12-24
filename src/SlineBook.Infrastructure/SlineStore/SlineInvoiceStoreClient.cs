using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SlineBook.Application.SlineStore;

namespace SlineBook.Infrastructure.SlineStore;

/// <summary>
/// SLINE's <c>/api/slinebook</c> routes (ADR-076). The key goes in the Authorization header only, redirects are never
/// followed so it cannot reach another server, and no message or exception repeats it.
/// </summary>
public sealed class SlineInvoiceStoreClient : ISlineInvoiceStoreClient, IDisposable
{
    private const int MaxRateLimitRetries = 3;

    private static readonly TimeSpan MaxRetryWait = TimeSpan.FromMinutes(1);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new RawJsonConverter() },
    };

    private readonly HttpClient _http;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public SlineInvoiceStoreClient(
        HttpMessageHandler? handler = null, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        handler ??= new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            ConnectTimeout = TimeSpan.FromSeconds(15),
        };

        // The server gives the store 60 seconds; a little more lets its own answer arrive first.
        _http = new HttpClient(handler, disposeHandler: true) { Timeout = TimeSpan.FromSeconds(90) };
        _delay = delay ?? Task.Delay;
    }

    public void Dispose() => _http.Dispose();

    public async Task<SlineStoreAccount> MeAsync(SlineConnection connection, CancellationToken cancellationToken = default)
    {
        var account = await GetAsync<SlineStoreAccount>(connection, "me", string.Empty, cancellationToken);
        return account.KeyName is not null && account.Organizations is not null ? account : throw WrongAddress();
    }

    public async Task<StoreChangesPage> ChangesAsync(
        SlineConnection connection, string ownerMst, long sinceSeq, int limit, CancellationToken cancellationToken = default)
    {
        var page = await GetAsync<ChangesBody>(
            connection,
            FormattableString.Invariant($"invoices/changes?ownerMst={Uri.EscapeDataString(ownerMst)}&sinceSeq={sinceSeq}&limit={limit}"),
            ownerMst,
            cancellationToken);
        return page is { NextSeq: { } next, HasMore: { } more, Invoices: { } invoices }
            ? new StoreChangesPage(next, more, invoices, page.Relations ?? [], page.DeletedKeys ?? [])
            : throw WrongAddress();
    }

    public async Task<StoreCoverage> CoverageAsync(
        SlineConnection connection, string ownerMst, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default)
    {
        var body = await GetAsync<CoverageBody>(
            connection,
            FormattableString.Invariant(
                $"invoices/coverage?ownerMst={Uri.EscapeDataString(ownerMst)}&fromDate={fromDate:yyyy-MM-dd}&toDate={toDate:yyyy-MM-dd}"),
            ownerMst,
            cancellationToken);
        if (body.MissingDates is not { } missing)
        {
            throw WrongAddress();
        }

        return new StoreCoverage(Dates(missing.Purchase), Dates(missing.Sold), body.FailedDetailCount);
    }

    private static List<DateOnly> Dates(IReadOnlyList<string>? values) =>
        (values ?? []).Select(v => StoreInvoiceMapper.TryDate(v, out var date) ? date : throw WrongAddress()).ToList();

    private static SlineStoreException WrongAddress() => new("sline.wrong_address", SlineStoreTexts.WrongAddress);

    private static SlineStoreException Unreachable() => new("sline.unreachable", SlineStoreTexts.Unreachable);

    private async Task<T> GetAsync<T>(
        SlineConnection connection, string path, string ownerMst, CancellationToken cancellationToken)
        where T : class
    {
        if (!SlineConnectionRules.TryNormalizeUrl(connection.ServerUrl, out var baseUrl))
        {
            throw new SlineStoreException("sline.url", SlineStoreTexts.InvalidUrl);
        }

        // A key with a line break would be repeated by the header's own exception.
        if (!SlineConnectionRules.IsKey(connection.ApiKey))
        {
            throw new SlineStoreException("sline.key_format", SlineStoreTexts.KeyFormat);
        }

        try
        {
            for (var attempt = 1; ; attempt++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/api/slinebook/{path}");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", connection.ApiKey);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                using var response = await _http.SendAsync(request, cancellationToken);

                if (response.StatusCode == HttpStatusCode.TooManyRequests && attempt <= MaxRateLimitRetries)
                {
                    await _delay(RetryWait(response, attempt), cancellationToken);
                    continue;
                }

                var body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
                if (response.StatusCode != HttpStatusCode.OK)
                {
                    throw Failure(response.StatusCode, body, ownerMst);
                }

                return JsonSerializer.Deserialize<T>(body, JsonOptions) ?? throw WrongAddress();
            }
        }
        catch (JsonException)
        {
            throw WrongAddress();
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException)
        {
            throw Unreachable();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's own timeout.
            throw Unreachable();
        }
    }

    private static TimeSpan RetryWait(HttpResponseMessage response, int attempt)
    {
        var asked = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(10 * (1 << attempt));
        return asked < TimeSpan.Zero ? TimeSpan.Zero : asked > MaxRetryWait ? MaxRetryWait : asked;
    }

    private static SlineStoreException Failure(HttpStatusCode status, byte[] body, string ownerMst) => (int)status switch
    {
        401 => new("sline.unauthorized", SlineStoreTexts.InvalidKey),
        403 => new("sline.forbidden", SlineStoreTexts.Forbidden(ownerMst)),
        429 => new("sline.rate_limited", SlineStoreTexts.TooManyRequests),
        400 => new("sline.bad_request", SlineStoreTexts.BadRequest(ErrorCode(body))),
        503 or 502 or 504 or 408 => Unreachable(),
        >= 300 and < 400 or 404 => WrongAddress(),
        var other => new("sline.server", SlineStoreTexts.ServerError(other)),
    };

    /// <summary><c>data.errorCode</c> of SLINE's error frame, names in any case; only a plain code is repeated.</summary>
    private static string ErrorCode(byte[] body)
    {
        try
        {
            var code = JsonSerializer.Deserialize<ErrorBody>(body, JsonOptions)?.Data?.ErrorCode;
            return code is { Length: > 0 and <= 60 } && code.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.')
                ? code
                : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    private sealed record ErrorBody(ErrorData? Data);

    private sealed record ErrorData(string? ErrorCode);

    private sealed record ChangesBody(
        long? NextSeq,
        bool? HasMore,
        IReadOnlyList<StoreInvoice>? Invoices,
        IReadOnlyList<StoreRelation>? Relations,
        IReadOnlyList<StoreDeletedKey>? DeletedKeys);

    private sealed record CoverageBody(MissingDays? MissingDates, int FailedDetailCount);

    private sealed record MissingDays(IReadOnlyList<string>? Purchase, IReadOnlyList<string>? Sold);

    /// <summary>Keeps <c>detailJson</c> as the bytes it arrived as, instead of reading it as base64.</summary>
    private sealed class RawJsonConverter : JsonConverter<byte[]>
    {
        public override byte[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            return Encoding.UTF8.GetBytes(document.RootElement.GetRawText());
        }

        public override void Write(Utf8JsonWriter writer, byte[] value, JsonSerializerOptions options) =>
            writer.WriteRawValue(value);
    }
}
