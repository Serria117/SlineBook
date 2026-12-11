using System.IO.Compression;
using System.Net;
using System.Text;
using SlineBook.Application.Common;
using SlineBook.Application.Portal;
using SlineBook.Infrastructure.Portal.Gdt;

namespace SlineBook.Infrastructure.Tests;

/// <summary>
/// The portal client against scripted responses shaped like the real ones (fixtures taken from SlineEtax);
/// no network, no tax account.
/// </summary>
public sealed class GdtPortalClientTests
{
    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Portal", name));

    private static byte[] Body(string fixtureName) => Encoding.UTF8.GetBytes(Fixture(fixtureName));

    private static Scenario NewScenario(string? typedAnswer = "ABCDEF")
    {
        var portal = new ScriptedPortal();
        var clock = new VirtualClock();
        var prompter = new FakePrompter(typedAnswer);
        var pacer = new PortalRequestPacer(clock.Read, (duration, _) => clock.Delay(duration), () => 0, () => DateTimeOffset.UtcNow);
        var client = new GdtPortalClient(new FakeSolver(), portal, pacer, prompter);
        return new Scenario(client, portal, prompter);
    }

    [Fact]
    public async Task Signs_in_with_a_CAPTCHA_and_keeps_the_token()
    {
        var scenario = NewScenario();
        using var client = scenario.Client;
        scenario.Portal
            .Add("GET", "/api/captcha", 200, Body("captcha_response.json"))
            .Add("POST", "/api/security-taxpayer/authenticate", 200, Body("auth_success.json"));

        var outcome = await client.AuthenticateAsync("0101234567", "mat-khau", TestContext.Current.CancellationToken);

        outcome.Success.ShouldBeTrue();
        outcome.Token.ShouldStartWith("eyJ");
        outcome.ExpiresAt.ShouldNotBeNull();
        scenario.Portal.Calls.ShouldBe(["GET /api/captcha", "POST /api/security-taxpayer/authenticate"]);
        scenario.Portal.Bodies.Any(body =>
                body.Contains("\"cvalue\":\"ABCDEF\"", StringComparison.Ordinal)
                && body.Contains("\"ckey\":\"test-captcha-key-uuid-12345\"", StringComparison.Ordinal))
            .ShouldBeTrue();
    }

    [Fact]
    public async Task Asks_the_user_for_the_CAPTCHA_after_three_rejections()
    {
        var scenario = NewScenario(typedAnswer: "HUMAN1");
        using var client = scenario.Client;
        scenario.Portal.Add("GET", "/api/captcha", 200, Body("captcha_response.json"), times: 4);
        scenario.Portal.Add("POST", "/api/security-taxpayer/authenticate", 999, Body("auth_captcha_invalid.json"), times: 3);
        scenario.Portal.Add("POST", "/api/security-taxpayer/authenticate", 200, Body("auth_success.json"));

        var outcome = await client.AuthenticateAsync("0101234567", "mat-khau", TestContext.Current.CancellationToken);

        outcome.Success.ShouldBeTrue();
        scenario.Prompter.Calls.ShouldBe(1);
        scenario.Prompter.LastReason.ShouldBe(PortalCaptchaAskReason.Rejected);
        scenario.Portal.Calls.Count(call => call == "GET /api/captcha").ShouldBe(4);
        scenario.Portal.Bodies.Any(body => body.Contains("\"cvalue\":\"HUMAN1\"", StringComparison.Ordinal)).ShouldBeTrue();
    }

    [Fact]
    public async Task Stops_at_once_on_a_wrong_password_and_never_asks_for_a_CAPTCHA()
    {
        var scenario = NewScenario();
        using var client = scenario.Client;
        scenario.Portal
            .Add("GET", "/api/captcha", 200, Body("captcha_response.json"))
            .Add("POST", "/api/security-taxpayer/authenticate", 401, Body("auth_bad_password.json"));

        var outcome = await client.AuthenticateAsync("0101234567", "sai", TestContext.Current.CancellationToken);

        outcome.Success.ShouldBeFalse();
        outcome.Failure.ShouldBe(PortalAuthFailure.BadPassword);
        scenario.Prompter.Calls.ShouldBe(0);
        scenario.Portal.Calls.Count(call => call.StartsWith("POST", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public async Task Stops_at_once_on_a_locked_account()
    {
        var scenario = NewScenario();
        using var client = scenario.Client;
        scenario.Portal
            .Add("GET", "/api/captcha", 200, Body("captcha_response.json"))
            .Add("POST", "/api/security-taxpayer/authenticate", 401, Body("auth_locked.json"));

        var outcome = await client.AuthenticateAsync("0101234567", "mat-khau", TestContext.Current.CancellationToken);

        outcome.Failure.ShouldBe(PortalAuthFailure.AccountLocked);
        scenario.Prompter.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task Does_not_ask_the_user_when_the_CAPTCHA_cannot_be_downloaded()
    {
        var scenario = NewScenario();
        using var client = scenario.Client;
        scenario.Portal.Add("GET", "/api/captcha", 500, []);

        var outcome = await client.AuthenticateAsync("0101234567", "mat-khau", TestContext.Current.CancellationToken);

        outcome.Failure.ShouldBe(PortalAuthFailure.CaptchaUnavailable);
        scenario.Prompter.Calls.ShouldBe(0);
        scenario.Portal.Calls.Any(call => call.StartsWith("POST", StringComparison.Ordinal)).ShouldBeFalse();
    }

    [Fact]
    public async Task Reads_a_page_and_its_next_cursor()
    {
        var scenario = NewScenario();
        using var client = scenario.Client;
        scenario.Portal
            .Add("GET", "/api/captcha", 200, Body("captcha_response.json"))
            .Add("GET", "/api/query/invoices/purchase", 200, Body("query_purchase_page1.json"));

        var outcome = await client.QueryAsync(
            new PortalInvoiceQuery(PortalInvoiceDirection.Purchase, PortalInvoiceSubsystem.Standard,
                new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), ResultFilter: 5),
            token: "token",
            TestContext.Current.CancellationToken);

        outcome.Success.ShouldBeTrue();
        outcome.Page!.Invoices.Count.ShouldBe(2);
        outcome.Page.Invoices[0].Id.ShouldBe("11020260101-0001");
        outcome.Page.Invoices[0].Series.ShouldBe("C26TLL");
        outcome.Page.Invoices[0].InvoiceNo.ShouldBe("0000001");
        outcome.Page.Total.ShouldBe(2);
        outcome.Page.NextState.ShouldBe("PAGE_CURSOR_2");

        // The portal only accepts its own date format in the filter, and the purchase list needs a result group.
        var url = scenario.Portal.Urls.Last();
        url.ShouldContain("tdlap=ge=01/10/2026T00:00:00");
        url.ShouldContain("tdlap=le=31/10/2026T23:59:59");
        url.ShouldContain("ttxly==5");
        url.ShouldContain("ckey=test-captcha-key-uuid-12345");
    }

    [Fact]
    public async Task Reports_the_day_limit_the_portal_asks_for()
    {
        var scenario = NewScenario();
        using var client = scenario.Client;
        scenario.Portal
            .Add("GET", "/api/captcha", 200, Body("captcha_response.json"))
            .Add("GET", "/api/query/invoices/sold", 400, Body("query_limit_exceeded_10days.json"));

        var outcome = await client.QueryAsync(
            new PortalInvoiceQuery(PortalInvoiceDirection.Sale, PortalInvoiceSubsystem.Standard,
                new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)),
            token: "token",
            TestContext.Current.CancellationToken);

        outcome.Success.ShouldBeFalse();
        outcome.Failure.ShouldBe(PortalQueryFailure.DayLimit);
        outcome.LimitDays.ShouldBe(10);
    }

    [Fact]
    public async Task Fetches_the_detail_JSON_byte_for_byte()
    {
        var scenario = NewScenario();
        using var client = scenario.Client;
        var json = Body("auth_success.json");
        scenario.Portal.Add("GET", "/api/sco-query/invoices/detail", 200, json);

        var outcome = await client.GetDetailAsync(
            new PortalInvoiceHeader("id", "1", "C26MSA", "25384", "0111330204", PortalInvoiceSubsystem.Pos),
            token: "token",
            TestContext.Current.CancellationToken);

        outcome.Success.ShouldBeTrue();
        outcome.Json!.SequenceEqual(json).ShouldBeTrue();
        scenario.Portal.Urls.Last().ShouldContain("nbmst=0111330204");
        scenario.Portal.Urls.Last().ShouldContain("khhdon=C26MSA");
    }

    [Fact]
    public async Task Reports_an_invoice_the_account_may_not_see()
    {
        var scenario = NewScenario();
        using var client = scenario.Client;
        scenario.Portal.Add("GET", "/api/query/invoices/detail", 500,
            Encoding.UTF8.GetBytes("""{"message":"Không có quyền xem hóa đơn này","requestId":"x"}"""));

        var outcome = await client.GetDetailAsync(
            new PortalInvoiceHeader("id", "1", "C26TLL", "1", "0109999999", PortalInvoiceSubsystem.Standard),
            token: "token",
            TestContext.Current.CancellationToken);

        outcome.Failure.ShouldBe(PortalDetailFailure.AccessDenied);
        outcome.HttpStatus.ShouldBe(500);
    }

    [Fact]
    public async Task Fetches_the_original_XML_of_one_invoice()
    {
        var scenario = NewScenario();
        using var client = scenario.Client;
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = archive.CreateEntry("1.xml").Open();
            entry.Write(Encoding.UTF8.GetBytes("<HDon/>"));
        }

        scenario.Portal.Add("GET", "/api/query/invoices/export-xml", 200, zip.ToArray());

        var outcome = await client.GetOriginalXmlAsync(
            new PortalInvoiceHeader("id", "1", "C26TLL", "0000001", "0109999999", PortalInvoiceSubsystem.Standard),
            token: "token",
            TestContext.Current.CancellationToken);

        outcome.Success.ShouldBeTrue();
        outcome.IsZip.ShouldBeTrue();
        outcome.Content!.SequenceEqual(zip.ToArray()).ShouldBeTrue();
        scenario.Portal.Urls.Last().ShouldContain("nbmst=0109999999");
        scenario.Portal.Urls.Last().ShouldContain("shdon=0000001");
    }

    [Fact]
    public async Task Reports_no_source_record_as_not_available_instead_of_an_error()
    {
        var scenario = NewScenario();
        using var client = scenario.Client;
        scenario.Portal.Add("GET", "/api/query/invoices/export-xml", 500,
            Encoding.UTF8.GetBytes("""{"message":"CQT chưa có hồ sơ gốc để xuất XML cho hóa đơn này."}"""));

        var outcome = await client.GetOriginalXmlAsync(
            new PortalInvoiceHeader("id", "1", "C26TLL", "0000001", "0109999999", PortalInvoiceSubsystem.Standard),
            token: "token",
            TestContext.Current.CancellationToken);

        outcome.Success.ShouldBeFalse();
        outcome.Failure.ShouldBe(PortalXmlFailure.NotAvailable);
        outcome.HttpStatus.ShouldBe(500);
    }

    private sealed record Scenario(GdtPortalClient Client, ScriptedPortal Portal, FakePrompter Prompter);

    private sealed class FakeSolver : IPortalCaptchaSolver
    {
        public Result<string> Solve(string svgMarkup) => Result.Success("ABCDEF");
    }

    private sealed class FakePrompter(string? answer) : ICaptchaAnswerPrompter
    {
        public int Calls { get; private set; }

        public PortalCaptchaAskReason? LastReason { get; private set; }

        public Task<string?> AskAsync(
            PortalCaptchaChallenge challenge,
            PortalCaptchaAskReason reason,
            CancellationToken cancellationToken)
        {
            Calls++;
            LastReason = reason;
            return Task.FromResult(answer);
        }
    }

    /// <summary>Answers each request from a script per method and path; an unscripted request is a 404.</summary>
    private sealed class ScriptedPortal : HttpMessageHandler
    {
        private readonly Dictionary<(string Method, string Path), Queue<(int Status, byte[] Body)>> _script = [];

        public List<string> Calls { get; } = [];

        public List<string> Urls { get; } = [];

        public List<string> Bodies { get; } = [];

        public ScriptedPortal Add(string method, string path, int status, byte[] body, int times = 1)
        {
            var key = (method, path);
            if (!_script.TryGetValue(key, out var queue))
            {
                _script[key] = queue = new Queue<(int, byte[])>();
            }

            for (var i = 0; i < times; i++)
            {
                queue.Enqueue((status, body));
            }

            return this;
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Calls.Add($"{request.Method.Method} {path}");
            Urls.Add(request.RequestUri.PathAndQuery);
            if (request.Content is not null)
            {
                Bodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));
            }

            if (!_script.TryGetValue((request.Method.Method, path), out var queue) || queue.Count == 0)
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            var (status, body) = queue.Dequeue();
            return new HttpResponseMessage((HttpStatusCode)status) { Content = new ByteArrayContent(body) };
        }
    }
}
