using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Partners;

namespace SlineBook.Infrastructure.TaxLookup;

/// <summary>Optional fallback credentials provider (e.g. from <c>appsettings.local.json</c>).</summary>
public sealed class CassoOptionsProvider(Func<string?> appId, Func<string?> appSecret)
{
    public string? GetAppId() => appId();

    public string? GetAppSecret() => appSecret();
}

/// <summary>
/// Tax code lookup via Casso Open Platform (<c>https://openapi.casso.vn</c>).
/// Reads <c>SLINEBOOK_CASSO_APP_ID</c> and <c>SLINEBOOK_CASSO_APP_SECRET</c> from environment variables
/// (falling back to <see cref="CassoOptionsProvider"/>), caches the OAuth2 JWT token, and caches lookup results in memory.
/// </summary>
public sealed class CassoTaxCodeLookupService : ITaxCodeLookupService, IDisposable
{
    public const string AppIdEnvVar = "SLINEBOOK_CASSO_APP_ID";
    public const string AppSecretEnvVar = "SLINEBOOK_CASSO_APP_SECRET";
    public const string DefaultBaseUrl = "https://openapi.casso.vn/";

    private static readonly TimeSpan ResultCacheTtl = TimeSpan.FromMinutes(15);

    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly Func<string, string?> _envReader;
    private readonly CassoOptionsProvider? _options;
    private readonly IClock _clock;
    private readonly ILogger<CassoTaxCodeLookupService> _logger;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private readonly ConcurrentDictionary<string, (TaxCodeInfo? Info, DateTimeOffset ExpiresAt)> _cache = new(StringComparer.OrdinalIgnoreCase);

    private string? _accessToken;
    private DateTimeOffset _tokenExpiresAt = DateTimeOffset.MinValue;

    public CassoTaxCodeLookupService(IClock clock, ILogger<CassoTaxCodeLookupService> logger, CassoOptionsProvider? options = null)
        : this(
            new HttpClient { BaseAddress = new Uri(DefaultBaseUrl), Timeout = TimeSpan.FromSeconds(10) },
            ReadEnvironmentVariable,
            clock,
            logger,
            ownsHttpClient: true,
            options)
    {
    }

    public CassoTaxCodeLookupService(
        HttpClient httpClient,
        Func<string, string?> envReader,
        IClock clock,
        ILogger<CassoTaxCodeLookupService> logger)
        : this(httpClient, envReader, clock, logger, ownsHttpClient: false, options: null)
    {
    }

    private CassoTaxCodeLookupService(
        HttpClient httpClient,
        Func<string, string?> envReader,
        IClock clock,
        ILogger<CassoTaxCodeLookupService> logger,
        bool ownsHttpClient,
        CassoOptionsProvider? options)
    {
        _httpClient = httpClient;
        if (_httpClient.BaseAddress is null)
        {
            _httpClient.BaseAddress = new Uri(DefaultBaseUrl);
        }

        _envReader = envReader;
        _clock = clock;
        _logger = logger;
        _ownsHttpClient = ownsHttpClient;
        _options = options;
    }

    public bool IsAvailable => !string.IsNullOrWhiteSpace(GetAppId()) && !string.IsNullOrWhiteSpace(GetAppSecret());

    public async Task<Result<TaxCodeInfo?>> LookupAsync(string taxCode, CancellationToken cancellationToken = default)
    {
        if (!IsAvailable)
        {
            return Result.Failure<TaxCodeInfo?>(new Error("tax_lookup.unconfigured", AppMessages.TaxLookupNotConfigured));
        }

        var clean = (taxCode ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(clean))
        {
            return Result.Failure<TaxCodeInfo?>(Error.Validation(AppMessages.TaxCodeInvalid));
        }

        if (_cache.TryGetValue(clean, out var cached) && _clock.Now < cached.ExpiresAt)
        {
            return Result.Success(cached.Info);
        }

        try
        {
            var tokenResult = await GetAccessTokenAsync(forceRefresh: false, cancellationToken);
            if (tokenResult.IsFailure)
            {
                return tokenResult.Error!;
            }

            using var firstResponse = await SendLookupRequestAsync(clean, tokenResult.Value, cancellationToken);
            var response = firstResponse;

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                var refreshed = await GetAccessTokenAsync(forceRefresh: true, cancellationToken);
                if (refreshed.IsFailure)
                {
                    return refreshed.Error!;
                }

                response = await SendLookupRequestAsync(clean, refreshed.Value, cancellationToken);
            }

            try
            {
                return await HandleLookupResponseAsync(response, clean, cancellationToken);
            }
            finally
            {
                if (!ReferenceEquals(response, firstResponse))
                {
                    response.Dispose();
                }
            }
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Casso tax lookup HTTP request failed for {TaxCode}", clean);
            return Result.Failure<TaxCodeInfo?>(new Error("tax_lookup.network_error", AppMessages.TaxLookupNetworkError));
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Casso tax lookup timed out for {TaxCode}", clean);
            return Result.Failure<TaxCodeInfo?>(new Error("tax_lookup.network_error", AppMessages.TaxLookupNetworkError));
        }
    }

    private async Task<HttpResponseMessage> SendLookupRequestAsync(string taxCode, string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"idkit/v1/business/{Uri.EscapeDataString(taxCode)}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return await _httpClient.SendAsync(request, cancellationToken);
    }

    private async Task<Result<TaxCodeInfo?>> HandleLookupResponseAsync(
        HttpResponseMessage response,
        string cleanTaxCode,
        CancellationToken cancellationToken)
    {
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            _cache[cleanTaxCode] = (null, _clock.Now.Add(ResultCacheTtl));
            return Result.Success<TaxCodeInfo?>(null);
        }

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            _logger.LogWarning("Casso tax lookup returned {StatusCode}", (int)response.StatusCode);
            return Result.Failure<TaxCodeInfo?>(new Error("tax_lookup.auth_failed", AppMessages.TaxLookupAuthFailed));
        }

        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            _logger.LogWarning("Casso tax lookup rate limited (429)");
            return Result.Failure<TaxCodeInfo?>(new Error("tax_lookup.rate_limited", AppMessages.TaxLookupRateLimited));
        }

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Casso tax lookup returned unexpected status {StatusCode}", (int)response.StatusCode);
            return Result.Failure<TaxCodeInfo?>(new Error("tax_lookup.network_error", AppMessages.TaxLookupNetworkError));
        }

        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        var info = ParseBusinessResponse(json, cleanTaxCode);
        _cache[cleanTaxCode] = (info, _clock.Now.Add(ResultCacheTtl));
        return Result.Success(info);
    }

    private async Task<Result<string>> GetAccessTokenAsync(bool forceRefresh, CancellationToken cancellationToken)
    {
        if (!forceRefresh && _accessToken is not null && _clock.Now < _tokenExpiresAt)
        {
            return Result.Success(_accessToken);
        }

        await _tokenLock.WaitAsync(cancellationToken);
        try
        {
            if (!forceRefresh && _accessToken is not null && _clock.Now < _tokenExpiresAt)
            {
                return Result.Success(_accessToken);
            }

            if (forceRefresh)
            {
                _accessToken = null;
                _tokenExpiresAt = DateTimeOffset.MinValue;
            }

            var appId = GetAppId();
            var appSecret = GetAppSecret();
            if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(appSecret))
            {
                return Result.Failure<string>(new Error("tax_lookup.unconfigured", AppMessages.TaxLookupNotConfigured));
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, "oauth/token")
            {
                Content = JsonContent.Create(new { app_id = appId, app_secret = appSecret }),
            };
            using var response = await _httpClient.SendAsync(request, cancellationToken);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                _logger.LogWarning("Casso OAuth token request failed with {StatusCode}", (int)response.StatusCode);
                return Result.Failure<string>(new Error("tax_lookup.auth_failed", AppMessages.TaxLookupAuthFailed));
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                _logger.LogWarning("Casso OAuth token request rate limited (429)");
                return Result.Failure<string>(new Error("tax_lookup.rate_limited", AppMessages.TaxLookupRateLimited));
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Casso OAuth token request failed with status {StatusCode}", (int)response.StatusCode);
                return Result.Failure<string>(new Error("tax_lookup.network_error", AppMessages.TaxLookupNetworkError));
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var token = GetString(root, "access_token", "accessToken");
            if (string.IsNullOrWhiteSpace(token))
            {
                _logger.LogWarning("Casso OAuth token response did not include access_token");
                return Result.Failure<string>(new Error("tax_lookup.auth_failed", AppMessages.TaxLookupAuthFailed));
            }

            var expiresInSeconds = GetInt32(root, "expires_in", "expiresIn") ?? 900;
            _accessToken = token;
            _tokenExpiresAt = _clock.Now.AddSeconds(Math.Max(30, expiresInSeconds - 60));
            return Result.Success(token);
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    internal static TaxCodeInfo? ParseBusinessResponse(string json, string fallbackTaxCode)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var payload = root;
        if (TryGetPropertyIgnoreCase(root, "business", out var businessProp) && businessProp.ValueKind == JsonValueKind.Object)
        {
            payload = businessProp;
        }
        else if (TryGetPropertyIgnoreCase(root, "data", out var dataProp) && dataProp.ValueKind == JsonValueKind.Object)
        {
            payload = TryGetPropertyIgnoreCase(dataProp, "business", out var nestedBusiness) && nestedBusiness.ValueKind == JsonValueKind.Object
                ? nestedBusiness
                : dataProp;
        }

        var name = GetString(payload, "name", "companyName", "company_name");
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var taxCode = GetString(payload, "taxCode", "tax_code", "id") ?? fallbackTaxCode;
        var address = GetString(payload, "address");
        var status = GetString(payload, "status", "status_text", "statusText");
        var shortName = GetString(payload, "shortName", "short_name", "name_short");
        var taxDepartment = GetString(payload, "taxDepartment", "tax_department", "tax_authority");

        return new TaxCodeInfo(taxCode.Trim(), name.Trim(), address?.Trim(), status?.Trim(), shortName?.Trim(), taxDepartment?.Trim());
    }

    private static string? GetString(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (TryGetPropertyIgnoreCase(element, name, out var prop) && prop.ValueKind == JsonValueKind.String)
            {
                var value = prop.GetString();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }
        }

        return null;
    }

    private static int? GetInt32(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (TryGetPropertyIgnoreCase(element, name, out var prop) && prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out var value))
            {
                return value;
            }
        }

        return null;
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement element, string propertyName, out JsonElement value)
    {
        if (element.TryGetProperty(propertyName, out value))
        {
            return true;
        }

        foreach (var prop in element.EnumerateObject())
        {
            if (string.Equals(prop.Name, propertyName, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private string? GetAppId()
    {
        var env = _envReader(AppIdEnvVar);
        if (!string.IsNullOrWhiteSpace(env))
        {
            return env.Trim();
        }

        var opt = _options?.GetAppId();
        return string.IsNullOrWhiteSpace(opt) ? null : opt.Trim();
    }

    private string? GetAppSecret()
    {
        var env = _envReader(AppSecretEnvVar);
        if (!string.IsNullOrWhiteSpace(env))
        {
            return env.Trim();
        }

        var opt = _options?.GetAppSecret();
        return string.IsNullOrWhiteSpace(opt) ? null : opt.Trim();
    }

    private static string? ReadEnvironmentVariable(string name)
    {
        var process = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Process);
        if (!string.IsNullOrWhiteSpace(process))
        {
            return process.Trim();
        }

        if (OperatingSystem.IsWindows())
        {
            var user = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
            if (!string.IsNullOrWhiteSpace(user))
            {
                return user.Trim();
            }
        }

        return null;
    }

    public void Dispose()
    {
        _tokenLock.Dispose();
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }
}
