using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.EInvoices;
using SlineBook.Application.Invoices;
using SlineBook.Application.Partners;
using SlineBook.Application.Vouchers;
using SlineBook.Domain.Catalogs;
using SlineBook.Domain.EInvoices;
using SlineBook.Domain.Partners;
using SlineBook.Domain.Vouchers;
using Line = SlineBook.Infrastructure.Tests.EInvoiceSamples.Line;

namespace SlineBook.Infrastructure.Tests;

/// <summary>From the e-invoice inbox to vouchers: import, drafts, remembered accounts, adjustments and replacements.</summary>
public sealed class EInvoiceFlowTests
{
    private const string Partner = "0100000001";
    private const string Consulting = "Phí dịch vụ tư vấn tháng 04/2026";

    private sealed class Books(PostgresFixture pg, DatasetSession session, string taxCode) : IAsyncDisposable
    {
        public string TaxCode { get; } = taxCode;

        public async Task<TResult> RunAsync<TCommand, TResult>(TCommand command)
        {
            await using var scope = pg.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IDatasetContext>().Open(session);
            var services = scope.ServiceProvider;
            var handler = services.GetService<ICommandHandler<TCommand, TResult>>();
            return handler is not null
                ? await handler.HandleAsync(command, TestContext.Current.CancellationToken)
                : await services.GetRequiredService<IQueryHandler<TCommand, TResult>>().HandleAsync(command, TestContext.Current.CancellationToken);
        }

        public Task<T?> SqlAsync<T>(string sql) => pg.ScalarAsync<T>(session.DatabaseName, sql);

        public async Task<Guid> LeafAsync(string prefix) => await SqlAsync<Guid>(
            $"select a.id from account a where a.number like '{prefix}%' and a.is_active and not exists (select 1 from account c where c.parent_id = a.id) order by a.number limit 1");

        public async Task<string> NumberOfAsync(Guid account) => (await SqlAsync<string>($"select number from account where id='{account}'"))!;

        /// <summary>Debits less credits of every account starting with the prefix.</summary>
        public async Task<decimal> BalanceAsync(string prefix) => await SqlAsync<decimal>(
            $"select coalesce(sum(case when e.side='Debit' then e.amount else -e.amount end), 0) from ledger_entry e join account a on a.id=e.account_id where a.number like '{prefix}%'");

        public Task<long> SettledAsync() => SqlAsync<long>("select coalesce(sum(amount), 0)::bigint from settlement");

        public EInvoiceSourceFile Purchase(string no, params Line[] lines) =>
            EInvoiceSamples.Xml(new(no, Partner, TaxCode, lines));

        public EInvoiceSamples.Invoice PurchaseInvoice(string no, params Line[] lines) =>
            new(no, Partner, TaxCode, lines);

        public EInvoiceSourceFile Sale(string no, params Line[] lines) =>
            EInvoiceSamples.Xml(new(no, TaxCode, Partner, lines));

        public async Task<ImportEInvoicesResult> ImportAsync(params EInvoiceSourceFile[] files)
        {
            var result = await RunAsync<ImportEInvoicesCommand, Result<ImportEInvoicesResult>>(new(files));
            result.IsSuccess.ShouldBeTrue(result.Error?.Message);
            return result.Value;
        }

        public async Task<Guid> IdAsync(string no) => await SqlAsync<Guid>($"select id from einvoice where invoice_no='{no}'");

        public async Task<EInvoiceDraft> DraftAsync(string no)
        {
            var result = await RunAsync<GetEInvoiceDraftQuery, Result<EInvoiceDraft>>(new(await IdAsync(no)));
            result.IsSuccess.ShouldBeTrue(result.Error?.Message);
            return result.Value;
        }

        /// <summary>Makes the voucher of a one-line invoice and returns its number.</summary>
        public async Task<string> CreateAsync(string no, Guid account, NewEInvoiceItem? item = null)
        {
            var draft = await DraftAsync(no);
            var result = await RunAsync<CreateEInvoiceVouchersCommand, Result<CreatedEInvoiceVouchers>>(new(
                draft.Invoice.Id,
                draft.PartnerId,
                draft.PartnerId is null ? new NewEInvoicePartner("Đối tượng thử", draft.Invoice.PartyTaxCode, null) : null,
                draft.PostingDate, true, null, null,
                draft.Lines.Select(l => new EInvoiceLineChoice(l.LineNo, item is null ? l.ItemId : null, item, account)).ToList(),
                UnassignedIsService: true));
            result.IsSuccess.ShouldBeTrue(result.Error?.Message);
            return result.Value.Numbers.ShouldHaveSingleItem();
        }

        public Task<Guid> VoucherAsync(string number) => SqlAsync<Guid>($"select id from voucher where number='{number}'");

        public async Task PostAsync(string number)
        {
            var result = await RunAsync<PostVoucherCommand, Result<PostVoucherOutcome>>(new(await VoucherAsync(number), true));
            result.IsSuccess.ShouldBeTrue(result.Error?.Message);
            result.Value.Posted.ShouldBeTrue();
        }

        public async Task UnpostAsync(string number)
        {
            var result = await RunAsync<UnpostVoucherCommand, Result>(new(await VoucherAsync(number)));
            result.IsSuccess.ShouldBeTrue(result.Error?.Message);
        }

        /// <summary>Settles the whole debt of a posted invoice, as a payment would.</summary>
        public async Task PayAsync(string number, decimal amount)
        {
            var entry = await SqlAsync<Guid>(
                $"select e.id from ledger_entry e join voucher v on v.id=e.voucher_id join account a on a.id=e.account_id where v.number='{number}' and a.number like '331%' and e.side='Credit' order by e.amount desc limit 1");
            var paid = await RunAsync<ApplyPaymentDiscountCommand, Result<SavedVoucher>>(new(entry, amount, new DateOnly(2026, 5, 15)));
            paid.IsSuccess.ShouldBeTrue(paid.Error?.Message);
        }

        public async Task<EInvoiceCorrection> CorrectionAsync(string no)
        {
            var result = await RunAsync<GetEInvoiceCorrectionQuery, Result<EInvoiceCorrection>>(new(await IdAsync(no)));
            result.IsSuccess.ShouldBeTrue(result.Error?.Message);
            return result.Value;
        }

        public Task<Result<CreatedEInvoiceVouchers>> CorrectAsync(EInvoiceCorrection c, AdjustmentKind reason = AdjustmentKind.Correction) =>
            RunAsync<CreateEInvoiceCorrectionCommand, Result<CreatedEInvoiceVouchers>>(
                new(c.Invoice.Id, c.OriginalId!.Value, reason, c.PostingDate, true, true, []));

        public ValueTask DisposeAsync() => pg.DisposeAsync();
    }

    private static async Task<Books> OpenAsync()
    {
        var pg = await PostgresFixture.CreateAsync();
        await pg.SignInAsAdminAsync();
        var ct = TestContext.Current.CancellationToken;
        var taxCode = "7" + RandomNumberGenerator.GetInt32(100_000_000, 999_999_999).ToString(CultureInfo.InvariantCulture);
        var company = await pg.Get<ICommandHandler<CreateCompanyCommand, Result<CompanyOption>>>()
            .HandleAsync(new CreateCompanyCommand("Công ty nhập hóa đơn", taxCode, null), ct);
        var created = await pg.Get<ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>>>()
            .HandleAsync(new CreateDatasetCommand(company.Value.Id, "Dữ liệu thử", "TT200", new DateOnly(2026, 1, 1)), ct);
        created.IsSuccess.ShouldBeTrue(created.Error?.Message);
        pg.Track(created.Value.DatabaseName);
        var session = (await pg.Get<IQueryHandler<OpenDatasetQuery, Result<DatasetSession>>>()
            .HandleAsync(new OpenDatasetQuery(created.Value.DatasetId, 2026), ct)).Value;
        return new Books(pg, session, taxCode);
    }

    [Fact]
    public async Task Import_skips_duplicates_and_refuses_another_companys_invoice()
    {
        await using var books = await OpenAsync();
        var file = books.Purchase("1", new Line(Consulting, 1_000_000m));

        var first = await books.ImportAsync(file, books.Sale("2", new Line("Dịch vụ bán", 500_000m)));
        var again = await books.ImportAsync(file);
        var foreign = await books.ImportAsync(EInvoiceSamples.Xml(new("3", Partner, "0100000002", [new Line("Khác", 1_000m)])));

        first.Added.ShouldBe(2);
        first.AddedSales.ShouldBe(1);
        again.Added.ShouldBe(0);
        again.Duplicates.ShouldBe(1);
        foreign.Added.ShouldBe(0);
        foreign.Rejected.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_newer_portal_detail_json_is_kept_even_when_a_voucher_was_made()
    {
        await using var books = await OpenAsync();
        var invoice = books.PurchaseInvoice("1", new Line(Consulting, 1_000_000m));
        await books.ImportAsync(EInvoiceSamples.PortalJson(invoice));
        await books.CreateAsync("1", await books.LeafAsync("642"));

        var changed = JsonNode.Parse(EInvoiceSamples.PortalJson(invoice).Content)!;
        // Re-serialising escapes Vietnamese, so the marker that proves the file was replaced is plain ASCII.
        changed["thtttoan"] = "CK";
        var again = await books.ImportAsync(new EInvoiceSourceFile("portal.json", Encoding.UTF8.GetBytes(changed.ToJsonString())));

        // The detail JSON is a snapshot of what the portal says today, so it is replaced even after a voucher was
        // made; the figures that were reviewed stay as they were (ADR-056, ADR-062).
        again.Added.ShouldBe(0);
        again.Duplicates.ShouldBe(0);
        again.Updated.ShouldBe(1);
        (await books.SqlAsync<long>("select count(*) from einvoice_file where kind='PortalJson'")).ShouldBe(1);
        (await books.SqlAsync<string>("select convert_from(content, 'UTF8') from einvoice_file where kind='PortalJson'"))!.ShouldContain("\"thtttoan\":\"CK\"");
        (await books.SqlAsync<string>("select payment_method_text from einvoice where invoice_no='1'")).ShouldBe("TM/CK");
        (await books.SqlAsync<long>("select count(*) from einvoice_voucher")).ShouldBe(1);
    }

    [Fact]
    public async Task A_later_fetch_that_reports_the_invoice_canceled_stops_it_being_postable_without_touching_its_figures()
    {
        await using var books = await OpenAsync();
        var invoice = books.PurchaseInvoice("1", new Line(Consulting, 1_000_000m));
        await books.ImportAsync(EInvoiceSamples.PortalJson(invoice));

        var canceled = JsonNode.Parse(EInvoiceSamples.PortalJson(invoice).Content)!;
        canceled["tthai"] = 6;
        var again = await books.ImportAsync(new EInvoiceSourceFile("portal.json", Encoding.UTF8.GetBytes(canceled.ToJsonString())));

        again.Added.ShouldBe(0);
        again.Updated.ShouldBe(1);

        var row = (await books.RunAsync<ListEInvoicesQuery, Result<IReadOnlyList<EInvoiceListItem>>>(new())).Value.ShouldHaveSingleItem();
        row.Issues.HasFlag(EInvoiceIssues.Canceled).ShouldBeTrue();
        row.TotalAmount.ShouldBe(1_080_000m);
    }

    [Fact]
    public async Task The_original_xml_upgrades_an_invoice_taken_in_from_the_portal_json()
    {
        await using var books = await OpenAsync();
        await books.ImportAsync(EInvoiceSamples.PortalJson(books.PurchaseInvoice("1", new Line(Consulting, 1_000_000m))));

        var upgraded = await books.ImportAsync(books.Purchase("1", new Line(Consulting, 1_000_000m)));

        upgraded.Added.ShouldBe(0);
        upgraded.Updated.ShouldBe(1);
        (await books.SqlAsync<string>("select source_kind from einvoice where invoice_no='1'")).ShouldBe("Xml");
        (await books.SqlAsync<long>("select count(*) from einvoice_file where kind='Xml'")).ShouldBe(1);
        // The detail JSON is carried over to the new row instead of being thrown away with the old one.
        (await books.SqlAsync<long>("select count(*) from einvoice_file where kind='PortalJson'")).ShouldBe(1);
    }

    [Fact]
    public async Task A_later_portal_detail_json_does_not_replace_the_original_xml_but_is_still_kept()
    {
        await using var books = await OpenAsync();
        await books.ImportAsync(books.Purchase("1", new Line(Consulting, 1_000_000m)));

        var later = await books.ImportAsync(EInvoiceSamples.PortalJson(books.PurchaseInvoice("1", new Line(Consulting, 1_000_000m))));

        later.Updated.ShouldBe(1);
        (await books.SqlAsync<string>("select source_kind from einvoice where invoice_no='1'")).ShouldBe("Xml");
        (await books.SqlAsync<long>("select count(*) from einvoice_file where kind='PortalJson'")).ShouldBe(1);
    }

    [Fact]
    public async Task A_draft_voucher_matches_the_invoice_and_the_choice_is_remembered_for_batch_creation()
    {
        await using var books = await OpenAsync();
        var expense = await books.LeafAsync("642");
        await books.ImportAsync(books.Purchase("1", new Line(Consulting, 1_000_000m)));

        var first = await books.DraftAsync("1");
        first.Lines.ShouldHaveSingleItem().AccountId.ShouldBeNull();
        var number = await books.CreateAsync("1", expense);
        (await books.SqlAsync<string>($"select status from voucher where number='{number}'")).ShouldBe("Draft");
        await books.PostAsync(number);
        (await books.BalanceAsync("331")).ShouldBe(-1_080_000m);
        (await books.BalanceAsync("1331")).ShouldBe(80_000m);

        await books.ImportAsync(books.Purchase("2", new Line(Consulting, 2_000_000m)));
        var line = (await books.DraftAsync("2")).Lines.ShouldHaveSingleItem();
        line.Match.ShouldBe(EInvoiceMatch.Remembered);
        line.AccountId.ShouldBe(expense);

        var batch = await books.RunAsync<BatchCreateEInvoiceVouchersCommand, Result<BatchEInvoiceResult>>(new([await books.IdAsync("2")], false));
        batch.Value.Vouchers.ShouldBe(1);
        batch.Value.Skipped.ShouldBeEmpty();
    }

    [Fact]
    public async Task Similar_names_and_the_usual_account_are_only_suggestions()
    {
        await using var books = await OpenAsync();
        var expense = await books.LeafAsync("642");
        await books.ImportAsync(books.Purchase("1", new Line(Consulting, 1_000_000m)));
        await books.CreateAsync("1", expense);

        await books.ImportAsync(
            books.Purchase("2", new Line("Phí dịch vụ tư vấn tháng 05/2026", 1_000_000m)),
            books.Purchase("3", new Line("Hỗ trợ cài đặt phần mềm", 300_000m)));

        var similar = (await books.DraftAsync("2")).Lines.ShouldHaveSingleItem();
        similar.Match.ShouldBe(EInvoiceMatch.Similar);
        similar.AccountId.ShouldBe(expense);
        var usual = (await books.DraftAsync("3")).Lines.ShouldHaveSingleItem();
        usual.Match.ShouldBe(EInvoiceMatch.PartnerUsual);
        usual.AccountId.ShouldBe(expense);

        var batch = await books.RunAsync<BatchCreateEInvoiceVouchersCommand, Result<BatchEInvoiceResult>>(
            new([await books.IdAsync("2"), await books.IdAsync("3")], false));
        batch.Value.Vouchers.ShouldBe(0);
        batch.Value.Skipped.Count.ShouldBe(2);
    }

    [Fact]
    public async Task An_item_without_its_own_account_takes_the_account_of_its_kind()
    {
        await using var books = await OpenAsync();
        await books.ImportAsync(books.Purchase("1", new Line("Thép tấm", 1_000_000m, Unit: "Tấm")));
        await books.CreateAsync("1", await books.LeafAsync("156"), new NewEInvoiceItem("HH01", "Thép tấm", ItemKind.Goods));
        await books.SqlAsync<int>("delete from item_mapping; update item set purchase_account_id = null; select 1");

        await books.ImportAsync(books.Purchase("2", new Line("Thép tấm", 1_000_000m, Unit: "Tấm")));
        var line = (await books.DraftAsync("2")).Lines.ShouldHaveSingleItem();

        line.Match.ShouldBe(EInvoiceMatch.SameName);
        (await books.NumberOfAsync(line.AccountId!.Value)).ShouldStartWith("156");
    }

    private static EInvoiceSourceFile Correcting(Books books, string no, int kind, params Line[] lines) => EInvoiceSamples.Xml(
        new(no, Partner, books.TaxCode, lines, Date: "2026-05-20", Relation: new(kind, "C26TAA", "1")));

    /// <summary>A posted 0% purchase of 31,200,000 and the adjustment moving part of it to 8%.</summary>
    private static async Task<string> PostedOriginalAndMixedAdjustmentAsync(Books books)
    {
        await books.ImportAsync(
            books.Purchase("1", new Line("Dịch vụ du lịch", 31_200_000m, "0%")),
            Correcting(books, "2", 2, new Line("Điều chỉnh giảm 0%", -6_555_500m, "0%"), new Line("Điều chỉnh tăng 8%", 6_069_907m)));
        var original = await books.CreateAsync("1", await books.LeafAsync("642"));
        await books.PostAsync(original);
        return original;
    }

    [Fact]
    public async Task A_mixed_adjustment_makes_a_reduction_and_a_purchase_that_net_to_nothing_owed()
    {
        await using var books = await OpenAsync();
        await PostedOriginalAndMixedAdjustmentAsync(books);

        var correction = await books.CorrectionAsync("2");
        correction.Mode.ShouldBe(EInvoiceCorrectionMode.Post);
        var created = await books.CorrectAsync(correction);
        created.IsSuccess.ShouldBeTrue(created.Error?.Message);
        created.Value.Numbers.Count.ShouldBe(2);
        foreach (var number in created.Value.Numbers)
        {
            await books.PostAsync(number);
        }

        (await books.BalanceAsync("331")).ShouldBe(-31_200_000m);
        (await books.BalanceAsync("642")).ShouldBe(31_200_000m - 485_593m);
        (await books.BalanceAsync("1331")).ShouldBe(485_593m);
        // The reduction settles against the original, which still owes more than that.
        (await books.SettledAsync()).ShouldBe(6_555_500);
        // A correction of a wrong invoice is declared in the original's period.
        (await books.SqlAsync<long>("select count(distinct filing_period_start) from vat_line")).ShouldBe(1);

        foreach (var number in created.Value.Numbers)
        {
            await books.UnpostAsync(number);
        }

        (await books.SettledAsync()).ShouldBe(0);
        (await books.BalanceAsync("1331")).ShouldBe(0m);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task With_the_original_paid_the_two_vouchers_settle_each_other_in_either_posting_order(bool increaseFirst)
    {
        await using var books = await OpenAsync();
        var original = await PostedOriginalAndMixedAdjustmentAsync(books);
        await books.PayAsync(original, 31_200_000m);

        var created = await books.CorrectAsync(await books.CorrectionAsync("2"));
        created.IsSuccess.ShouldBeTrue(created.Error?.Message);
        var numbers = increaseFirst ? created.Value.Numbers.Reverse().ToList() : created.Value.Numbers.ToList();
        foreach (var number in numbers)
        {
            await books.PostAsync(number);
        }

        (await books.SettledAsync()).ShouldBe(31_200_000 + 6_555_500);
        (await books.BalanceAsync("331")).ShouldBe(0m);

        await books.UnpostAsync(numbers[0]);
        (await books.SettledAsync()).ShouldBe(31_200_000);
    }

    [Fact]
    public async Task A_reduction_waits_until_the_original_is_posted()
    {
        await using var books = await OpenAsync();
        await books.ImportAsync(
            books.Purchase("1", new Line("Dịch vụ", 1_000_000m)),
            Correcting(books, "2", 2, new Line("Điều chỉnh giảm", -100_000m)));
        await books.CreateAsync("1", await books.LeafAsync("642"));

        var refused = await books.CorrectAsync(await books.CorrectionAsync("2"));

        refused.IsFailure.ShouldBeTrue();
        (await books.SqlAsync<long>("select count(*) from voucher")).ShouldBe(1);
    }

    [Fact]
    public async Task An_adjustment_that_changes_no_money_is_only_linked()
    {
        await using var books = await OpenAsync();
        await books.ImportAsync(
            books.Purchase("1", new Line("Dịch vụ", 1_000_000m)),
            Correcting(books, "2", 2, new Line("Sửa tên người mua", 0m)));
        var original = await books.CreateAsync("1", await books.LeafAsync("642"));

        var correction = await books.CorrectionAsync("2");
        correction.Mode.ShouldBe(EInvoiceCorrectionMode.LinkOnly);
        var linked = await books.CorrectAsync(correction);

        linked.Value.Numbers.ShouldBe([original]);
        (await books.SqlAsync<long>("select count(*) from voucher")).ShouldBe(1);
        (await books.SqlAsync<long>("select count(*) from einvoice_voucher")).ShouldBe(2);
    }

    [Theory]
    [InlineData(AdjustmentKind.Correction, "511")]
    [InlineData(AdjustmentKind.Discount, "521")]
    public async Task A_sales_reduction_goes_to_revenue_for_a_wrong_invoice_and_to_deductions_otherwise(AdjustmentKind reason, string account)
    {
        await using var books = await OpenAsync();
        await books.ImportAsync(
            books.Sale("1", new Line("Dịch vụ bán", 1_000_000m)),
            EInvoiceSamples.Xml(new("2", books.TaxCode, Partner, [new Line("Điều chỉnh giảm", -100_000m)], Date: "2026-05-20", Relation: new(2, "C26TAA", "1"))));
        var original = await books.CreateAsync("1", await books.LeafAsync("5113"));
        await books.PostAsync(original);

        var created = await books.CorrectAsync(await books.CorrectionAsync("2"), reason);
        created.IsSuccess.ShouldBeTrue(created.Error?.Message);
        var number = created.Value.Numbers.ShouldHaveSingleItem();
        await books.PostAsync(number);

        (await books.SqlAsync<long>(
            $"select count(*) from ledger_entry e join account a on a.id=e.account_id join voucher v on v.id=e.voucher_id where v.number='{number}' and e.side='Debit' and a.number like '{account}%'"))
            .ShouldBe(1);
        (await books.BalanceAsync("131")).ShouldBe(1_080_000m - 108_000m);
    }

    [Fact]
    public async Task An_original_replaced_before_it_was_recorded_is_left_out_and_the_replacement_is_used()
    {
        await using var books = await OpenAsync();
        await books.ImportAsync(
            books.Purchase("1", new Line("Dịch vụ", 1_000_000m)),
            Correcting(books, "2", 1, new Line("Dịch vụ", 900_000m)));

        (await books.RunAsync<GetEInvoiceDraftQuery, Result<EInvoiceDraft>>(new(await books.IdAsync("1")))).IsFailure.ShouldBeTrue();
        var correction = await books.CorrectionAsync("2");

        correction.Mode.ShouldBe(EInvoiceCorrectionMode.PickOriginal);
        (await books.RunAsync<GetEInvoiceDraftQuery, Result<EInvoiceDraft>>(new(correction.Invoice.Id, null, true))).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task A_replacement_swaps_the_vouchers_while_the_original_is_free()
    {
        await using var books = await OpenAsync();
        var expense = await books.LeafAsync("642");
        // The replacement arrives after the original was recorded.
        await books.ImportAsync(books.Purchase("1", new Line("Dịch vụ", 1_000_000m)));
        var original = await books.CreateAsync("1", expense);
        await books.PostAsync(original);
        await books.ImportAsync(Correcting(books, "2", 1, new Line("Dịch vụ", 900_000m)));

        // Generating it as an ordinary invoice would count the purchase twice.
        (await books.RunAsync<GetEInvoiceDraftQuery, Result<EInvoiceDraft>>(new(await books.IdAsync("2")))).IsFailure.ShouldBeTrue();
        var correction = await books.CorrectionAsync("2");
        correction.Mode.ShouldBe(EInvoiceCorrectionMode.Replace);
        var draft = (await books.RunAsync<GetEInvoiceDraftQuery, Result<EInvoiceDraft>>(new(correction.Invoice.Id, null, true))).Value;
        var swapped = await books.RunAsync<ReplaceEInvoiceVouchersCommand, Result<CreatedEInvoiceVouchers>>(new(
            new CreateEInvoiceVouchersCommand(
                draft.Invoice.Id, draft.PartnerId, null, draft.PostingDate, true, null, null,
                draft.Lines.Select(l => new EInvoiceLineChoice(l.LineNo, null, null, expense)).ToList(),
                UnassignedIsService: true),
            correction.ReplaceIds));

        swapped.IsSuccess.ShouldBeTrue(swapped.Error?.Message);
        (await books.SqlAsync<long>("select count(*) from voucher")).ShouldBe(1);
        (await books.SqlAsync<decimal>("select total_amount from voucher")).ShouldBe(972_000m);
        (await books.BalanceAsync("331")).ShouldBe(0m);
    }

    [Fact]
    public async Task A_replacement_of_a_paid_original_records_only_the_difference()
    {
        await using var books = await OpenAsync();
        // The replacement arrives after the original was recorded.
        await books.ImportAsync(books.Purchase("1", new Line("Dịch vụ", 1_000_000m)));
        var original = await books.CreateAsync("1", await books.LeafAsync("642"));
        await books.PostAsync(original);
        await books.ImportAsync(Correcting(books, "2", 1, new Line("Dịch vụ", 900_000m)));
        // Goods and tax are separate debts; paying either is enough to keep the original.
        await books.PayAsync(original, 1_000_000m);

        var correction = await books.CorrectionAsync("2");

        correction.Mode.ShouldBe(EInvoiceCorrectionMode.Difference);
        correction.Decrease.Goods.ShouldBe(100_000m);
        correction.Decrease.Tax.ShouldBe(8_000m);
        correction.Increase.Lines.ShouldBeEmpty();
        var created = await books.CorrectAsync(correction);
        created.IsSuccess.ShouldBeTrue(created.Error?.Message);
        await books.PostAsync(created.Value.Numbers.ShouldHaveSingleItem());
        (await books.BalanceAsync("642")).ShouldBe(900_000m);
        (await books.BalanceAsync("1331")).ShouldBe(72_000m);
    }

    private static async Task<EInvoiceFill> FillAsync(Books books, Guid? partnerId, params string[] numbers)
    {
        var ids = new List<Guid>();
        foreach (var no in numbers)
        {
            ids.Add(await books.IdAsync(no));
        }

        var result = await books.RunAsync<FillFromEInvoicesQuery, Result<EInvoiceFill>>(new(ids, VoucherType.PurchaseInvoice, partnerId));
        result.IsSuccess.ShouldBeTrue(result.Error?.Message);
        return result.Value;
    }

    private static async Task<Guid> SupplierAsync(Books books, NewEInvoicePartner info)
    {
        var saved = await books.RunAsync<SavePartnerCommand, Result<SavedPartner>>(new(
            null, null, true, PartnerKind.Organization, new PartnerInfo(info.Name, TaxCode: info.TaxCode),
            [new PartnerRoleSettings(PartnerRoleType.Supplier)]));
        saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
        return saved.Value.Id;
    }

    /// <summary>Saves a voucher the way the entry form does after taking the invoices.</summary>
    private static Task<Result<SavedVoucher>> SaveFilledAsync(Books books, EInvoiceFill fill, Guid account) =>
        books.RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(new(
            null, VoucherType.PurchaseInvoice, null, fill.PostingDate, fill.PostingDate, fill.InvoiceDate, fill.PartnerId, fill.Description,
            fill.Lines.Select(l => new InvoiceLineInput(
                l.AccountId ?? account, l.Amount, ItemName: l.ItemName, DiscountAmount: l.DiscountAmount, VatKey: l.VatKey)).ToList(),
            fill.VatLines,
            TradeKind: TradeKind.Services,
            EInvoiceIds: fill.Sources.Select(s => s.Id).ToList()));

    [Fact]
    public async Task Filling_a_voucher_asks_for_a_missing_partner_then_ties_every_invoice_on_save()
    {
        await using var books = await OpenAsync();
        await books.ImportAsync(
            books.Purchase("1", new Line("Dịch vụ A", 1_000_000m)),
            books.Purchase("3", new Line("Dịch vụ B", 500_000m)));

        var first = await FillAsync(books, null, "1", "3");
        first.NewPartner.ShouldNotBeNull().TaxCode.ShouldBe(Partner);
        first.Lines.ShouldBeEmpty();
        var fill = await FillAsync(books, await SupplierAsync(books, first.NewPartner), "1", "3");

        fill.Lines.Select(l => l.Amount).ShouldBe([1_000_000m, 500_000m]);
        fill.Lines.ShouldAllBe(l => l.VatKey == "8");
        fill.VatLines.Select(v => v.InvoiceNo).ShouldBe(["1", "3"]);
        fill.Description.ShouldContain("số 1");
        fill.Description.ShouldContain("số 3");
        // Asking saves nothing.
        (await books.SqlAsync<long>("select count(*) from voucher")).ShouldBe(0);

        var saved = await SaveFilledAsync(books, fill, await books.LeafAsync("642"));

        saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
        (await books.SqlAsync<decimal>("select total_amount from voucher")).ShouldBe(1_620_000m);
        (await books.SqlAsync<long>("select count(*) from einvoice_voucher")).ShouldBe(2);

        // The same invoices cannot go on a second voucher, and nothing of it is left behind.
        var again = await SaveFilledAsync(books, fill, await books.LeafAsync("642"));
        again.IsFailure.ShouldBeTrue();
        (await books.SqlAsync<long>("select count(*) from voucher")).ShouldBe(1);
    }

    [Fact]
    public async Task Filling_refuses_invoices_of_two_partners()
    {
        await using var books = await OpenAsync();
        await books.ImportAsync(
            books.Purchase("1", new Line("Dịch vụ", 1_000_000m)),
            EInvoiceSamples.Xml(new("2", "0100000002", books.TaxCode, [new Line("Dịch vụ", 200_000m)])));

        var result = await books.RunAsync<FillFromEInvoicesQuery, Result<EInvoiceFill>>(
            new([await books.IdAsync("1"), await books.IdAsync("2")], VoucherType.PurchaseInvoice));

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task Filling_refuses_an_invoice_that_mixes_goods_and_services()
    {
        await using var books = await OpenAsync();
        var expense = await books.LeafAsync("642");
        var goods = await books.LeafAsync("156");
        await books.ImportAsync(books.Purchase("1", new Line("Phí lắp đặt", 100_000m), new Line("Máy bơm", 900_000m)));
        var draft = await books.DraftAsync("1");
        var supplier = await SupplierAsync(books, new NewEInvoicePartner("Nhà cung cấp thử", Partner, null));
        // The accounts chosen here are what the next invoice with the same lines is offered.
        var created = await books.RunAsync<CreateEInvoiceVouchersCommand, Result<CreatedEInvoiceVouchers>>(new(
            draft.Invoice.Id, supplier, null, draft.PostingDate, true, null, null,
            draft.Lines.Select((l, i) => new EInvoiceLineChoice(l.LineNo, null, null, i == 0 ? expense : goods)).ToList(),
            UnassignedIsService: true));
        created.IsSuccess.ShouldBeTrue(created.Error?.Message);
        await books.ImportAsync(books.Purchase("2", new Line("Phí lắp đặt", 100_000m), new Line("Máy bơm", 900_000m)));

        var result = await books.RunAsync<FillFromEInvoicesQuery, Result<EInvoiceFill>>(
            new([await books.IdAsync("2")], VoucherType.PurchaseInvoice, supplier));

        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("einvoice.fill_mixed");
    }

    [Fact]
    public async Task A_replacement_of_one_invoice_on_a_shared_voucher_books_only_its_difference()
    {
        await using var books = await OpenAsync();
        var expense = await books.LeafAsync("642");
        await books.ImportAsync(
            books.Purchase("1", new Line("Dịch vụ A", 1_000_000m)),
            books.Purchase("3", new Line("Dịch vụ B", 500_000m)));
        var supplier = await SupplierAsync(books, new NewEInvoicePartner("Nhà cung cấp thử", Partner, null));
        var saved = await SaveFilledAsync(books, await FillAsync(books, supplier, "1", "3"), expense);
        saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
        await books.PostAsync(saved.Value.Number);
        await books.ImportAsync(Correcting(books, "2", 1, new Line("Dịch vụ A", 900_000m)));

        var correction = await books.CorrectionAsync("2");

        // Swapping the voucher would lose invoice 3.
        correction.Mode.ShouldBe(EInvoiceCorrectionMode.Difference);
        correction.Decrease.Goods.ShouldBe(100_000m);
        correction.Decrease.Tax.ShouldBe(8_000m);
        correction.Increase.Lines.ShouldBeEmpty();
        var created = await books.CorrectAsync(correction);
        created.IsSuccess.ShouldBeTrue(created.Error?.Message);
        await books.PostAsync(created.Value.Numbers.ShouldHaveSingleItem());
        (await books.BalanceAsync("642")).ShouldBe(1_400_000m);
        (await books.BalanceAsync("1331")).ShouldBe(112_000m);
    }
}
