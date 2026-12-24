using System.Net;
using System.Net.Sockets;
using System.Text;
using SlineBook.Application.SlineStore;
using SlineBook.Infrastructure.SlineStore;

namespace SlineBook.Infrastructure.Tests;

public sealed class SlineInvoiceStoreClientTests
{
    private const string Key = "slb_secret-0123456789";

    private static readonly SlineConnection Connection = new("https://sline.example.com", Key);

    private sealed class Fake(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(respond(request));
        }
    }

    private static HttpResponseMessage Response(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Reads_a_page_with_numbers_as_strings_and_the_detail_as_it_came()
    {
        const string Detail = """{ "shdon": 7,   "tgtttbso": 1080000.50 }""";
        var fake = new Fake(_ => Response(HttpStatusCode.OK, $$"""
            {"NextSeq":12,"HasMore":false,"Invoices":[{"key":"k","totalAmount":"1080000.50","totalTaxAmount":80000,
             "detailJson":{{Detail}}}],"relations":null,"deletedKeys":[{"key":"d","deletedAt":"2026-05-01T00:00:00Z"}]}
            """));
        using var client = new SlineInvoiceStoreClient(fake);

        var page = await client.ChangesAsync(Connection, "0101234567", 5, 100, TestContext.Current.CancellationToken);

        page.NextSeq.ShouldBe(12);
        var invoice = page.Invoices.ShouldHaveSingleItem();
        invoice.TotalAmount.ShouldBe(1080000.50m);
        invoice.TotalTaxAmount.ShouldBe(80000m);
        Encoding.UTF8.GetString(invoice.DetailJson!).ShouldBe(Detail);
        page.Relations.ShouldBeEmpty();
        page.DeletedKeys.ShouldHaveSingleItem();
        var request = fake.Requests.ShouldHaveSingleItem();
        request.RequestUri!.ToString().ShouldBe(
            "https://sline.example.com/api/slinebook/invoices/changes?ownerMst=0101234567&sinceSeq=5&limit=100");
        request.Headers.Authorization!.ToString().ShouldBe("Bearer " + Key);
    }

    [Theory]
    [InlineData(401, "", "sline.unauthorized")]
    [InlineData(403, """{"Data":{"ErrorCode":"slinebook_org_not_allowed"}}""", "sline.forbidden")]
    [InlineData(400, """{"data":{"errorCode":"invalid_request"}}""", "sline.bad_request")]
    [InlineData(503, "", "sline.unreachable")]
    [InlineData(500, "boom", "sline.server")]
    [InlineData(302, "", "sline.wrong_address")]
    [InlineData(200, "<html></html>", "sline.wrong_address")]
    [InlineData(200, "{}", "sline.wrong_address")]
    public async Task Failures_are_typed_and_never_carry_the_key(int status, string body, string code)
    {
        using var client = new SlineInvoiceStoreClient(new Fake(_ => Response((HttpStatusCode)status, body)));

        var error = await Should.ThrowAsync<SlineStoreException>(
            () => client.ChangesAsync(Connection, "0101234567", 0, 100, TestContext.Current.CancellationToken));

        error.Code.ShouldBe(code);
        error.ToString().ShouldNotContain(Key);
        if (status == 403)
        {
            error.Message.ShouldContain("0101234567");
        }
    }

    [Fact]
    public async Task Waits_and_retries_when_told_to_slow_down_then_gives_up()
    {
        var waits = new List<TimeSpan>();
        var fake = new Fake(_ => Response(HttpStatusCode.TooManyRequests, "slow down"));
        using var client = new SlineInvoiceStoreClient(fake, (wait, _) =>
        {
            waits.Add(wait);
            return Task.CompletedTask;
        });

        var error = await Should.ThrowAsync<SlineStoreException>(() => client.MeAsync(Connection, TestContext.Current.CancellationToken));

        error.Code.ShouldBe("sline.rate_limited");
        fake.Requests.Count.ShouldBe(4);
        waits.Count.ShouldBe(3);
        waits.ShouldAllBe(w => w <= TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task A_key_is_never_sent_over_plain_http_to_another_machine()
    {
        var fake = new Fake(_ => Response(HttpStatusCode.OK, "{}"));
        using var client = new SlineInvoiceStoreClient(fake);

        await Should.ThrowAsync<SlineStoreException>(
            () => client.MeAsync(new SlineConnection("http://sline.example.com", Key), TestContext.Current.CancellationToken));

        fake.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_redirect_is_not_followed()
    {
        var ct = TestContext.Current.CancellationToken;
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        using var server = new HttpListener();
        server.Prefixes.Add($"http://localhost:{port}/");
        server.Start();
        var paths = new List<string>();
        var serving = Task.Run(
            async () =>
            {
                while (server.IsListening)
                {
                    var context = await server.GetContextAsync();
                    paths.Add(context.Request.Url!.AbsolutePath);
                    context.Response.StatusCode = 302;
                    context.Response.RedirectLocation = $"http://localhost:{port}/elsewhere";
                    context.Response.Close();
                }
            },
            ct);
        using var client = new SlineInvoiceStoreClient();

        var error = await Should.ThrowAsync<SlineStoreException>(
            () => client.MeAsync(new SlineConnection($"http://localhost:{port}", Key), ct));

        error.Code.ShouldBe("sline.wrong_address");
        paths.ShouldBe(["/api/slinebook/me"]);
        server.Stop();
        await serving.ContinueWith(_ => { }, ct);
    }
}
