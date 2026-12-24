using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.EInvoices;
using SlineBook.Application.SlineStore;
using SlineBook.Infrastructure.Connections;
using SlineBook.Infrastructure.SlineStore;
using Line = SlineBook.Infrastructure.Tests.EInvoiceSamples.Line;

namespace SlineBook.Infrastructure.Tests;

/// <summary>From the SLINE invoice store to the inbox (ADR-076), with a made-up store and a temporary database.</summary>
public sealed class InvoiceStoreSyncTests
{
    private const string Seller = "0100000001";

    /// <summary>Serves the pages given to it by the cursor they were asked for.</summary>
    private sealed class FakeStore : ISlineInvoiceStoreClient
    {
        public Dictionary<long, StoreChangesPage> Pages { get; } = [];

        public List<long> Asked { get; } = [];

        public long? FailAt { get; set; }

        public Task<SlineStoreAccount> MeAsync(SlineConnection connection, CancellationToken cancellationToken = default) =>
            Task.FromResult(new SlineStoreAccount("test", DateTimeOffset.UtcNow.AddYears(1), []));

        public Task<StoreChangesPage> ChangesAsync(
            SlineConnection connection, string ownerMst, long sinceSeq, int limit, CancellationToken cancellationToken = default)
        {
            Asked.Add(sinceSeq);
            return sinceSeq == FailAt
                ? throw new SlineStoreException("sline.unreachable", SlineStoreTexts.Unreachable)
                : Task.FromResult(Pages.GetValueOrDefault(sinceSeq) ?? new StoreChangesPage(sinceSeq, false, [], [], []));
        }

        public Task<StoreCoverage> CoverageAsync(
            SlineConnection connection, string ownerMst, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default) =>
            Task.FromResult(new StoreCoverage([], [], 0));

        /// <summary>One page holding everything, from cursor 0.</summary>
        public void Only(params StoreInvoice[] invoices)
        {
            Pages.Clear();
            Pages[0] = Page(10, false, invoices);
        }

        public static StoreChangesPage Page(long next, bool more, params StoreInvoice[] invoices) =>
            new(next, more, invoices, [], []);
    }

    private sealed class Books(PostgresFixture pg, DatasetSession session, string taxCode, FakeStore store) : IAsyncDisposable
    {
        public string TaxCode { get; } = taxCode;

        public FakeStore Store { get; } = store;

        public DateOnly Start { get; set; } = session.AccountingStartDate;

        public EInvoiceSamples.Invoice Purchase(string no, decimal amount = 1_000_000m, string date = "2026-05-10") =>
            new(no, Seller, TaxCode, [new Line("Phí dịch vụ", amount)], date);

        public async Task<TResult> RunAsync<TCommand, TResult>(TCommand command)
        {
            await using var scope = pg.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IDatasetContext>().Open(session with { AccountingStartDate = Start });
            var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<TCommand, TResult>>();
            return await handler.HandleAsync(command, TestContext.Current.CancellationToken);
        }

        public async Task<SyncInvoiceStoreResult> SyncAsync(bool fromStart = false)
        {
            var result = await RunAsync<SyncInvoiceStoreCommand, Result<SyncInvoiceStoreResult>>(new(fromStart));
            result.IsSuccess.ShouldBeTrue(result.Error?.Message);
            return result.Value;
        }

        public async Task ImportAsync(params EInvoiceSourceFile[] files)
        {
            var result = await RunAsync<ImportEInvoicesCommand, Result<ImportEInvoicesResult>>(new(files));
            result.IsSuccess.ShouldBeTrue(result.Error?.Message);
        }

        public Task<T?> SqlAsync<T>(string sql) => pg.ScalarAsync<T>(session.DatabaseName, sql);

        /// <summary>Makes the voucher of a one-line invoice, as the inbox does.</summary>
        public async Task CreateVoucherAsync(string no)
        {
            var id = await SqlAsync<Guid>($"select id from einvoice where invoice_no='{no}'");
            var account = await SqlAsync<Guid>(
                "select a.id from account a where a.number like '642%' and a.is_active and not exists (select 1 from account c where c.parent_id = a.id) order by a.number limit 1");
            await using var scope = pg.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IDatasetContext>().Open(session);
            var draft = (await scope.ServiceProvider.GetRequiredService<IQueryHandler<GetEInvoiceDraftQuery, Result<EInvoiceDraft>>>()
                .HandleAsync(new(id), TestContext.Current.CancellationToken)).Value;
            var result = await RunAsync<CreateEInvoiceVouchersCommand, Result<CreatedEInvoiceVouchers>>(new(
                id,
                draft.PartnerId,
                draft.PartnerId is null ? new NewEInvoicePartner("Đối tượng thử", draft.Invoice.PartyTaxCode, null) : null,
                draft.PostingDate, true, null, null,
                draft.Lines.Select(l => new EInvoiceLineChoice(l.LineNo, l.ItemId, null, account)).ToList(),
                UnassignedIsService: true));
            result.IsSuccess.ShouldBeTrue(result.Error?.Message);
        }

        public async ValueTask DisposeAsync() => await pg.DisposeAsync();
    }

    private static async Task<Books> OpenAsync()
    {
        var fake = new FakeStore();
        var path = Path.Combine(Path.GetTempPath(), "slinebook-tests", Guid.NewGuid() + ".json");
        var connection = new SlineConnectionStore(new DpapiSecretProtector(), path);
        var ct = TestContext.Current.CancellationToken;
        await connection.SaveAsync(new SlineConnection("https://sline.example.com", "slb_test"), ct);
        var pg = await PostgresFixture.CreateAsync(services =>
        {
            services.AddSingleton<ISlineConnectionStore>(connection);
            services.AddSingleton<ISlineInvoiceStoreClient>(fake);
        });
        await pg.SignInAsAdminAsync();
        var taxCode = "7" + RandomNumberGenerator.GetInt32(100_000_000, 999_999_999).ToString(CultureInfo.InvariantCulture);
        var company = await pg.Get<ICommandHandler<CreateCompanyCommand, Result<CompanyOption>>>()
            .HandleAsync(new CreateCompanyCommand("Công ty đồng bộ kho", taxCode, null), ct);
        var created = await pg.Get<ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>>>()
            .HandleAsync(new CreateDatasetCommand(company.Value.Id, "Dữ liệu thử", "TT200", new DateOnly(2026, 1, 1)), ct);
        created.IsSuccess.ShouldBeTrue(created.Error?.Message);
        pg.Track(created.Value.DatabaseName);
        var session = (await pg.Get<IQueryHandler<OpenDatasetQuery, Result<DatasetSession>>>()
            .HandleAsync(new OpenDatasetQuery(created.Value.DatasetId, 2026), ct)).Value;
        return new Books(pg, session, taxCode, fake);
    }

    [Fact]
    public async Task Syncing_twice_adds_each_invoice_once()
    {
        await using var books = await OpenAsync();
        var sale = new EInvoiceSamples.Invoice("2", books.TaxCode, Seller, [new Line("Bán", 500_000m)]);
        books.Store.Only(
            InvoiceStoreSamples.Record(books.Purchase("1")),
            InvoiceStoreSamples.Record(sale, kind: "Sold", owner: books.TaxCode));

        var first = await books.SyncAsync();
        var again = await books.SyncAsync(fromStart: true);

        first.AddedPurchases.ShouldBe(1);
        first.AddedSales.ShouldBe(1);
        (again.AddedPurchases + again.AddedSales).ShouldBe(0);
        again.Updated.ShouldBe(0);
        again.Duplicates.ShouldBe(2);
        (await books.SqlAsync<long>("select count(*) from einvoice_file")).ShouldBe(2);
        (await books.SqlAsync<long>("select next_seq from invoice_store_state where last_synced_at is not null")).ShouldBe(10);
    }

    [Fact]
    public async Task A_failure_in_the_second_page_keeps_the_first_and_continues_from_there()
    {
        await using var books = await OpenAsync();
        books.Store.Pages[0] = FakeStore.Page(5, true, InvoiceStoreSamples.Record(books.Purchase("1")));
        books.Store.Pages[5] = FakeStore.Page(9, false, InvoiceStoreSamples.Record(books.Purchase("2")));
        books.Store.FailAt = 5;

        var failed = await books.SyncAsync();

        failed.Error.ShouldBe(SlineStoreTexts.Unreachable);
        failed.AddedPurchases.ShouldBe(1);
        (await books.SqlAsync<long>("select next_seq from invoice_store_state where last_synced_at is null and last_error is not null")).ShouldBe(5);

        books.Store.FailAt = null;
        books.Store.Asked.Clear();
        var resumed = await books.SyncAsync();

        books.Store.Asked.ShouldBe([5]);
        resumed.Error.ShouldBeNull();
        resumed.AddedPurchases.ShouldBe(1);
        (await books.SqlAsync<long>("select count(*) from invoice_store_state where last_error is null and last_synced_at is not null")).ShouldBe(1);
    }

    [Fact]
    public async Task A_cursor_that_does_not_move_stops_the_sync()
    {
        await using var books = await OpenAsync();
        books.Store.Pages[0] = FakeStore.Page(0, true);

        (await books.SyncAsync()).Error.ShouldBe(SlineStoreTexts.CursorStuck);
    }

    [Fact]
    public async Task Detail_arriving_later_completes_the_invoice()
    {
        await using var books = await OpenAsync();
        var invoice = books.Purchase("1");
        books.Store.Only(InvoiceStoreSamples.Record(invoice, withDetail: false));
        var first = await books.SyncAsync();

        books.Store.Only(InvoiceStoreSamples.Record(invoice));
        var second = await books.SyncAsync(fromStart: true);

        first.MissingDetail.ShouldBe(1);
        second.Updated.ShouldBe(1);
        (await books.SqlAsync<long>("select count(*) from einvoice")).ShouldBe(1);
        (await books.SqlAsync<long>("select count(*) from einvoice_line")).ShouldBe(1);
        (await books.SqlAsync<string>("select source_kind from einvoice")).ShouldBe("PortalJson");
    }

    [Fact]
    public async Task An_invoice_with_vouchers_keeps_its_figures()
    {
        await using var books = await OpenAsync();
        books.Store.Only(InvoiceStoreSamples.Record(books.Purchase("1")));
        await books.SyncAsync();
        await books.CreateVoucherAsync("1");

        books.Store.Only(InvoiceStoreSamples.Record(books.Purchase("1", 2_000_000m), "Canceled"));
        await books.SyncAsync(fromStart: true);

        (await books.SqlAsync<decimal>("select total_amount from einvoice")).ShouldBe(1_080_000m);
        (await books.SqlAsync<long>("select count(*) from einvoice where issues & 128 <> 0")).ShouldBe(1);
        (await books.SqlAsync<long>("select count(*) from einvoice_voucher")).ShouldBe(1);
    }

    [Fact]
    public async Task Deletion_on_the_store_only_labels_and_coming_back_removes_the_label()
    {
        await using var books = await OpenAsync();
        var invoice = books.Purchase("1");
        books.Store.Only(InvoiceStoreSamples.Record(invoice));
        await books.SyncAsync();

        books.Store.Pages[10] = new StoreChangesPage(
            11, false, [], [],
            [new StoreDeletedKey(InvoiceStoreSamples.Key(invoice, books.TaxCode), DateTimeOffset.UtcNow), new StoreDeletedKey("junk", DateTimeOffset.UtcNow)]);
        var deleted = await books.SyncAsync();

        deleted.DeletedOnStore.ShouldBe(1);
        deleted.BadKeys.ShouldBe(["junk"]);
        (await books.SqlAsync<long>("select count(*) from einvoice where store_deleted_at is not null")).ShouldBe(1);

        books.Store.Pages[11] = FakeStore.Page(12, false, InvoiceStoreSamples.Record(invoice));
        await books.SyncAsync();

        (await books.SqlAsync<long>("select count(*) from einvoice where store_deleted_at is null")).ShouldBe(1);
    }

    [Fact]
    public async Task A_relation_in_another_page_is_applied_to_the_invoice_already_read()
    {
        await using var books = await OpenAsync();
        var original = books.Purchase("1");
        var replacement = books.Purchase("2");
        books.Store.Pages[0] = FakeStore.Page(
            5, true, InvoiceStoreSamples.Record(original), InvoiceStoreSamples.Record(replacement, withDetail: false));
        books.Store.Pages[5] = new StoreChangesPage(
            6, false, [],
            [new StoreRelation(InvoiceStoreSamples.Key(replacement, books.TaxCode), "Replacement", "1", "C26TAA", "1", null)],
            []);

        await books.SyncAsync();

        (await books.SqlAsync<string>("select related_invoice_no from einvoice where invoice_no='2'")).ShouldBe("1");
        (await books.SqlAsync<long>("select count(*) from einvoice where invoice_no='1' and issues & 4 <> 0")).ShouldBe(1);
    }

    [Fact]
    public async Task An_accounting_start_moved_earlier_reads_from_the_beginning()
    {
        await using var books = await OpenAsync();
        books.Start = new DateOnly(2026, 5, 1);
        books.Store.Only(InvoiceStoreSamples.Record(books.Purchase("1", date: "2026-04-10")));
        var first = await books.SyncAsync();

        books.Start = new DateOnly(2026, 1, 1);
        books.Store.Asked.Clear();
        var second = await books.SyncAsync();

        first.SkippedBeforeStart.ShouldBe(1);
        books.Store.Asked[0].ShouldBe(0);
        second.AddedPurchases.ShouldBe(1);
    }

    [Fact]
    public async Task A_detail_json_fetched_from_the_portal_is_kept()
    {
        await using var books = await OpenAsync();
        var invoice = books.Purchase("1");
        var fetched = EInvoiceSamples.PortalJson(invoice);
        await books.ImportAsync(fetched);
        books.Store.Only(InvoiceStoreSamples.Record(invoice with { SellerName = "Tên khác" }));

        var result = await books.SyncAsync();

        result.Duplicates.ShouldBe(1);
        (await books.SqlAsync<string>("select sha256 from einvoice_file")).ShouldBe(Convert.ToHexString(SHA256.HashData(fetched.Content)));
    }

    [Fact]
    public async Task The_original_xml_stays_the_best_source()
    {
        await using var books = await OpenAsync();
        var invoice = books.Purchase("1");
        await books.ImportAsync(EInvoiceSamples.Xml(invoice));
        books.Store.Only(InvoiceStoreSamples.Record(invoice, "Canceled"));

        var result = await books.SyncAsync();

        result.Updated.ShouldBe(1);
        (await books.SqlAsync<string>("select source_kind from einvoice")).ShouldBe("Xml");
        (await books.SqlAsync<int>("select portal_status from einvoice")).ShouldBe(6);
        (await books.SqlAsync<long>("select count(*) from einvoice_file")).ShouldBe(2);
    }
}
