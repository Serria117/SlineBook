using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Portal;
using Line = SlineBook.Infrastructure.Tests.EInvoiceSamples.Line;

namespace SlineBook.Infrastructure.Tests;

/// <summary>The listing pass of a portal run, against a fake session; the real portal is never called.</summary>
public sealed class FetchPortalInvoicesTests
{
    private const string FirstSeller = "0100000001";
    private const string SecondSeller = "0100000002";
    private static readonly DateOnly From = new(2026, 5, 1);
    private static readonly DateOnly To = new(2026, 5, 25);

    private static readonly (DateOnly From, DateOnly To)[] TenDayChunks =
    [
        (new(2026, 5, 1), new(2026, 5, 10)),
        (new(2026, 5, 11), new(2026, 5, 20)),
        (new(2026, 5, 21), new(2026, 5, 25)),
    ];

    private sealed class FakePortal(Func<PortalInvoiceQuery, PortalQueryOutcome> answer)
        : IPortalSessionFactory, IPortalSession, IPortalCredentialStore
    {
        public string BuyerTaxCode { get; set; } = string.Empty;

        public List<PortalInvoiceQuery> Queries { get; } = [];

        public List<PortalInvoiceHeader> Details { get; } = [];

        public IPortalSession Create(ICaptchaAnswerPrompter? prompter) => this;

        public Task<PortalAuthOutcome> SignInAsync(string username, string password, CancellationToken cancellationToken = default) =>
            Task.FromResult(PortalAuthOutcome.Ok("token", 3600));

        public Task<PortalQueryOutcome> QueryAsync(PortalInvoiceQuery query, CancellationToken cancellationToken = default)
        {
            Queries.Add(query);

            // A run that keeps asking for the same range must fail the test instead of hanging it.
            Queries.Count.ShouldBeLessThan(20);
            return Task.FromResult(answer(query));
        }

        public Task<PortalDetailOutcome> GetDetailAsync(PortalInvoiceHeader invoice, CancellationToken cancellationToken = default)
        {
            Details.Add(invoice);
            var json = EInvoiceSamples.PortalJson(new(
                invoice.InvoiceNo, invoice.SellerTaxCode, BuyerTaxCode, [new Line("Dịch vụ thử", 1_000_000m)], Series: invoice.Series));
            return Task.FromResult(PortalDetailOutcome.Ok(json.Content));
        }

        public Task<PortalXmlOutcome> GetOriginalXmlAsync(PortalInvoiceHeader invoice, CancellationToken cancellationToken = default) =>
            Task.FromResult(PortalXmlOutcome.Fail(PortalXmlFailure.NotAvailable, null));

        public Task<PortalCredential?> FindAsync(Guid companyId, CancellationToken cancellationToken = default) =>
            Task.FromResult<PortalCredential?>(new PortalCredential("user", "test-only"));

        public Task SaveAsync(Guid companyId, PortalCredential credential, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task RemoveAsync(Guid companyId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public void Dispose()
        {
        }
    }

    /// <summary>Fetches one purchase list (group 5) into a new dataset.</summary>
    private static async Task<FetchPortalInvoicesResult> FetchAsync(FakePortal portal)
    {
        await using var pg = await PostgresFixture.CreateAsync(services =>
        {
            services.AddSingleton<IPortalSessionFactory>(portal);
            services.AddSingleton<IPortalCredentialStore>(portal);
        });
        await pg.SignInAsAdminAsync();
        var ct = TestContext.Current.CancellationToken;
        portal.BuyerTaxCode = "7" + RandomNumberGenerator.GetInt32(100_000_000, 999_999_999).ToString(CultureInfo.InvariantCulture);
        var company = await pg.Get<ICommandHandler<CreateCompanyCommand, Result<CompanyOption>>>()
            .HandleAsync(new CreateCompanyCommand("Công ty tải hóa đơn", portal.BuyerTaxCode, null), ct);
        var created = await pg.Get<ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>>>()
            .HandleAsync(new CreateDatasetCommand(company.Value.Id, "Dữ liệu thử", "TT200", new DateOnly(2026, 1, 1)), ct);
        created.IsSuccess.ShouldBeTrue(created.Error?.Message);
        pg.Track(created.Value.DatabaseName);
        var session = (await pg.Get<IQueryHandler<OpenDatasetQuery, Result<DatasetSession>>>()
            .HandleAsync(new OpenDatasetQuery(created.Value.DatasetId, 2026), ct)).Value;

        await using var scope = pg.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IDatasetContext>().Open(session);
        var result = await scope.ServiceProvider
            .GetRequiredService<ICommandHandler<FetchPortalInvoicesCommand, Result<FetchPortalInvoicesResult>>>()
            .HandleAsync(new FetchPortalInvoicesCommand(From, To, IncludeSold: false, Groups: PortalListGroups.Coded), ct);
        result.IsSuccess.ShouldBeTrue(result.Error?.Message);
        return result.Value;
    }

    private static PortalInvoiceHeader Header(string seller, string no) =>
        new($"{seller}-{no}", "1", "C26TAA", no, seller, PortalInvoiceSubsystem.Standard);

    private static PortalQueryOutcome Page(params PortalInvoiceHeader[] invoices) =>
        PortalQueryOutcome.Ok(new PortalInvoicePage(invoices, null, invoices.Length));

    private static bool IsWholeRange(PortalInvoiceQuery query) => query.From == From && query.To == To;

    private static PortalQueryOutcome TenDaysOnly() =>
        PortalQueryOutcome.Fail(PortalQueryFailure.DayLimit, PortalTexts.QueryFailed, 10);

    [Fact]
    public async Task Two_sellers_with_the_same_series_and_number_are_both_downloaded()
    {
        // The repeated row is the same invoice and is still taken once.
        var portal = new FakePortal(_ => Page(Header(FirstSeller, "1"), Header(SecondSeller, "1"), Header(FirstSeller, "1")));

        var result = await FetchAsync(portal);

        portal.Details.Select(x => x.SellerTaxCode).ShouldBe([FirstSeller, SecondSeller]);
        result.Failures.ShouldBeEmpty();
        result.Queried.ShouldBe(2);
        result.Added.ShouldBe(2);
    }

    [Fact]
    public async Task A_day_limit_answer_leads_to_every_chunk_being_queried()
    {
        var portal = new FakePortal(query => IsWholeRange(query)
            ? TenDaysOnly()
            : Page(Header(FirstSeller, query.From.Day.ToString(CultureInfo.InvariantCulture))));

        var result = await FetchAsync(portal);

        portal.Queries.Skip(1).Select(q => (q.From, q.To)).ShouldBe(TenDayChunks);
        portal.Details.Select(x => x.InvoiceNo).ShouldBe(["1", "11", "21"]);
        result.Failures.ShouldBeEmpty();
        result.Added.ShouldBe(3);
    }

    [Fact]
    public async Task A_failed_chunk_is_recorded_with_its_dates_and_the_others_are_still_queried()
    {
        var portal = new FakePortal(query => IsWholeRange(query)
            ? TenDaysOnly()
            : query.From.Day == 11
                ? PortalQueryOutcome.Fail(PortalQueryFailure.Network, PortalTexts.PortalUnreachable)
                : Page(Header(FirstSeller, query.From.Day.ToString(CultureInfo.InvariantCulture))));

        var result = await FetchAsync(portal);

        portal.Queries.Skip(1).Select(q => (q.From, q.To)).ShouldBe(TenDayChunks);
        portal.Details.Select(x => x.InvoiceNo).ShouldBe(["1", "21"]);
        result.Failures.ShouldHaveSingleItem().Invoice.ShouldEndWith("11/05/2026 – 20/05/2026");
    }

    [Theory]
    [InlineData(PortalQueryFailure.Unauthorized)]
    [InlineData(PortalQueryFailure.CaptchaCancelled)]
    public async Task A_lost_session_or_a_closed_captcha_dialog_stops_the_remaining_chunks(PortalQueryFailure failure)
    {
        var portal = new FakePortal(query => IsWholeRange(query)
            ? TenDaysOnly()
            : PortalQueryOutcome.Fail(failure, PortalTexts.QueryFailed));

        var result = await FetchAsync(portal);

        portal.Queries.Count.ShouldBe(2);
        result.Failures.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_day_limit_the_range_already_meets_is_a_failure_and_not_an_endless_loop()
    {
        var portal = new FakePortal(_ => PortalQueryOutcome.Fail(PortalQueryFailure.DayLimit, PortalTexts.QueryFailed, 31));

        var result = await FetchAsync(portal);

        portal.Queries.ShouldHaveSingleItem();
        result.Failures.ShouldHaveSingleItem();
    }
}
