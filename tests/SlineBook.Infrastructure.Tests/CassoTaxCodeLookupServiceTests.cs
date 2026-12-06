using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using SlineBook.Application.Abstractions;
using SlineBook.Infrastructure.TaxLookup;

namespace SlineBook.Infrastructure.Tests;

public sealed class CassoTaxCodeLookupServiceTests
{
    [Fact]
    public async Task Unconfigured_env_vars_report_unavailable_and_return_unconfigured_error()
    {
        using var handler = new FakeHandler(_ => throw new InvalidOperationException("No HTTP call expected."));
        using var http = new HttpClient(handler);
        using var service = new CassoTaxCodeLookupService(
            http,
            _ => null,
            new TestClock(DateTimeOffset.UtcNow),
            NullLogger<CassoTaxCodeLookupService>.Instance);

        service.IsAvailable.ShouldBeFalse();
        var result = await service.LookupAsync("0316794479", TestContext.Current.CancellationToken);
        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("tax_lookup.unconfigured");
        handler.TokenCalls.ShouldBe(0);
    }

    [Fact]
    public async Task Lookup_fetches_and_caches_token_and_result()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 12, 6, 4, 0, 0, TimeSpan.Zero));
        using var handler = new FakeHandler(req =>
        {
            if (req.RequestUri!.AbsolutePath == "/oauth/token")
            {
                return JsonResponse(HttpStatusCode.OK, """{"access_token":"tok-1","expires_in":900}""");
            }

            req.Headers.Authorization?.Parameter.ShouldBe("tok-1");
            return req.RequestUri.AbsolutePath switch
            {
                "/idkit/v1/business/0316794479" => JsonResponse(
                    HttpStatusCode.OK,
                    """{"business":{"taxCode":"0316794479","name":"CÔNG TY TNHH CASSO","shortName":"CASSO","address":"TP.HCM","status":"NNT đang hoạt động","taxDepartment":"Thuế TP.HCM"}}"""),
                "/idkit/v1/business/0109752720" => JsonResponse(
                    HttpStatusCode.OK,
                    """{"error":0,"data":{"tax_code":"0109752720","name":"CÔNG TY ABC","name_short":"ABC","address":"Hà Nội","status_text":"Đang hoạt động"}}"""),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        });

        using var http = new HttpClient(handler);
        using var service = CreateConfiguredService(http, clock);

        service.IsAvailable.ShouldBeTrue();

        var first = await service.LookupAsync("0316794479", TestContext.Current.CancellationToken);
        first.IsSuccess.ShouldBeTrue();
        first.Value.ShouldNotBeNull();
        first.Value.Name.ShouldBe("CÔNG TY TNHH CASSO");
        first.Value.ShortName.ShouldBe("CASSO");
        first.Value.Address.ShouldBe("TP.HCM");

        // Second lookup for the same tax code hits in-memory result cache.
        var cached = await service.LookupAsync("0316794479", TestContext.Current.CancellationToken);
        cached.IsSuccess.ShouldBeTrue();
        cached.Value!.Name.ShouldBe("CÔNG TY TNHH CASSO");
        handler.LookupCalls.ShouldBe(1);

        // Different tax code reuses the cached JWT token.
        var second = await service.LookupAsync("0109752720", TestContext.Current.CancellationToken);
        second.IsSuccess.ShouldBeTrue();
        second.Value!.Name.ShouldBe("CÔNG TY ABC");
        second.Value.ShortName.ShouldBe("ABC");
        handler.TokenCalls.ShouldBe(1);
        handler.LookupCalls.ShouldBe(2);
    }

    [Fact]
    public async Task Unauthorized_lookup_refreshes_token_once_and_retries()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 12, 6, 4, 0, 0, TimeSpan.Zero));
        var tokenIndex = 0;

        using var handler = new FakeHandler(req =>
        {
            if (req.RequestUri!.AbsolutePath == "/oauth/token")
            {
                tokenIndex++;
                return JsonResponse(HttpStatusCode.OK, $$"""{"access_token":"tok-{{tokenIndex}}","expires_in":900}""");
            }

            if (req.Headers.Authorization?.Parameter == "tok-1")
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }

            return JsonResponse(HttpStatusCode.OK, """{"business":{"taxCode":"0316794479","name":"CÔNG TY TEST"}}""");
        });

        using var http = new HttpClient(handler);
        using var service = CreateConfiguredService(http, clock);

        var result = await service.LookupAsync("0316794479", TestContext.Current.CancellationToken);
        result.IsSuccess.ShouldBeTrue();
        result.Value!.Name.ShouldBe("CÔNG TY TEST");
        handler.TokenCalls.ShouldBe(2);
        handler.LookupCalls.ShouldBe(2);
    }

    [Fact]
    public async Task Not_found_returns_null_and_rate_limit_returns_error()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 12, 6, 4, 0, 0, TimeSpan.Zero));
        using var handler = new FakeHandler(req =>
        {
            if (req.RequestUri!.AbsolutePath == "/oauth/token")
            {
                return JsonResponse(HttpStatusCode.OK, """{"access_token":"tok-1","expires_in":900}""");
            }

            return req.RequestUri.AbsolutePath switch
            {
                "/idkit/v1/business/0000000000" => new HttpResponseMessage(HttpStatusCode.NotFound),
                "/idkit/v1/business/1111111111" => new HttpResponseMessage(HttpStatusCode.TooManyRequests),
                _ => new HttpResponseMessage(HttpStatusCode.BadRequest),
            };
        });

        using var http = new HttpClient(handler);
        using var service = CreateConfiguredService(http, clock);

        var notFound = await service.LookupAsync("0000000000", TestContext.Current.CancellationToken);
        notFound.IsSuccess.ShouldBeTrue();
        notFound.Value.ShouldBeNull();

        var limited = await service.LookupAsync("1111111111", TestContext.Current.CancellationToken);
        limited.IsFailure.ShouldBeTrue();
        limited.Error!.Code.ShouldBe("tax_lookup.rate_limited");
    }

    private static CassoTaxCodeLookupService CreateConfiguredService(HttpClient http, IClock clock) =>
        new(
            http,
            name => name switch
            {
                CassoTaxCodeLookupService.AppIdEnvVar => "test-app-id",
                CassoTaxCodeLookupService.AppSecretEnvVar => "test-app-secret",
                _ => null,
            },
            clock,
            NullLogger<CassoTaxCodeLookupService>.Instance);

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class TestClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset Now { get; set; } = now;

        public DateOnly Today => DateOnly.FromDateTime(Now.DateTime);
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public int TokenCalls { get; private set; }
        public int LookupCalls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/oauth/token")
            {
                TokenCalls++;
            }
            else if (request.RequestUri.AbsolutePath.StartsWith("/idkit/v1/business/", StringComparison.Ordinal))
            {
                LookupCalls++;
            }

            return Task.FromResult(responder(request));
        }
    }
}
