using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Invoices;
using SlineBook.Application.Partners;
using SlineBook.Application.Reports;
using SlineBook.Application.Vouchers;
using SlineBook.Domain.Partners;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Infrastructure.Tests;

/// <summary>Step 8.2: purchase and sales invoices with VAT and the receipt/payment generated for immediate payment (D1).</summary>
public sealed class InvoiceTests
{
    private static readonly DateOnly Day = new(2026, 5, 20);

    private sealed class Context(PostgresFixture pg, DatasetSession session, Guid supplier, Guid customer, Guid expense, Guid revenue)
        : IAsyncDisposable
    {
        public PostgresFixture Pg { get; } = pg;

        public string Database => session.DatabaseName;

        public Guid Supplier { get; } = supplier;

        public Guid Customer { get; } = customer;

        public Guid Expense { get; } = expense;

        public Guid Revenue { get; } = revenue;

        public async Task<TResult> RunAsync<TCommand, TResult>(TCommand command)
        {
            await using var scope = Pg.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IDatasetContext>().Open(session);
            var services = scope.ServiceProvider;
            var handler = services.GetService<ICommandHandler<TCommand, TResult>>();
            return handler is not null
                ? await handler.HandleAsync(command, TestContext.Current.CancellationToken)
                : await services.GetRequiredService<IQueryHandler<TCommand, TResult>>().HandleAsync(command, TestContext.Current.CancellationToken);
        }

        public async Task<long> CountAsync(string sql) => await Pg.ScalarAsync<long>(Database, sql);

        public ValueTask DisposeAsync() => Pg.DisposeAsync();
    }

    private static async Task<Context> CreateAsync(string regime = "TT200")
    {
        var pg = await PostgresFixture.CreateAsync();
        await pg.SignInAsAdminAsync();
        var ct = TestContext.Current.CancellationToken;
        var taxCode = "7" + RandomNumberGenerator.GetInt32(100_000_000, 999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var company = await pg.Get<ICommandHandler<CreateCompanyCommand, Result<CompanyOption>>>()
            .HandleAsync(new CreateCompanyCommand("Công ty hóa đơn", taxCode, null), ct);
        var created = await pg.Get<ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>>>()
            .HandleAsync(new CreateDatasetCommand(company.Value.Id, "Dữ liệu hóa đơn", regime, new DateOnly(2026, 1, 1)), ct);
        created.IsSuccess.ShouldBeTrue(created.Error?.Message);
        pg.Track(created.Value.DatabaseName);
        var session = (await pg.Get<IQueryHandler<OpenDatasetQuery, Result<DatasetSession>>>()
            .HandleAsync(new OpenDatasetQuery(created.Value.DatasetId, 2026), ct)).Value;

        async Task<Guid> PartnerAsync(string name, PartnerRoleType role)
        {
            await using var scope = pg.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IDatasetContext>().Open(session);
            var saved = await scope.ServiceProvider.GetRequiredService<ICommandHandler<SavePartnerCommand, Result<SavedPartner>>>()
                .HandleAsync(new SavePartnerCommand(null, null, true, PartnerKind.Organization, new PartnerInfo(name), [new PartnerRoleSettings(role, null)]), ct);
            saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
            return saved.Value.Id;
        }

        async Task<Guid> LeafAsync(string prefix) => await pg.ScalarAsync<Guid>(
            session.DatabaseName,
            $"select a.id from account a where a.number like '{prefix}%' and a.is_active and not exists (select 1 from account c where c.parent_id = a.id) order by a.number limit 1");

        return new Context(
            pg,
            session,
            await PartnerAsync("Nhà cung cấp A", PartnerRoleType.Supplier),
            await PartnerAsync("Khách hàng B", PartnerRoleType.Customer),
            await LeafAsync("642"),
            await LeafAsync("511"));
    }

    private static VatLineInput Vat(VatDirection direction, decimal goods, decimal rate) => new(direction, goods, rate, 0m);

    private static SaveInvoiceCommand Purchase(Context ctx, PaymentMethod method = PaymentMethod.None, decimal paid = 0m, Guid? id = null, uint rowVersion = 0) =>
        new(id, VoucherType.PurchaseInvoice, null, Day, Day, Day, ctx.Supplier, "Mua dịch vụ",
            [new InvoiceLineInput(ctx.Expense, 1_000_000m, "Dịch vụ A"), new InvoiceLineInput(ctx.Expense, 500_000m, "Dịch vụ B")],
            [Vat(VatDirection.Input, 1_500_000m, 10m)],
            method, null, paid, RowVersion: rowVersion, TradeKind: TradeKind.Services);

    [Fact]
    public async Task A_purchase_invoice_posts_expense_and_input_vat_against_the_supplier_account()
    {
        await using var ctx = await CreateAsync();

        var saved = await ctx.RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(Purchase(ctx));
        saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);

        var voucher = (await ctx.RunAsync<GetVoucherQuery, Result<VoucherDto>>(new GetVoucherQuery(saved.Value.Id))).Value;
        voucher.TotalAmount.ShouldBe(1_650_000m);
        voucher.Lines.Count.ShouldBe(3);
        voucher.Lines.Count(l => l.Kind == VoucherLineKind.Tax).ShouldBe(1);
        var vat = voucher.VatLines!.Single();
        vat.VatAmount.ShouldBe(150_000m);
        vat.FilingPeriodStart.ShouldBe(new DateOnly(2026, 4, 1)); // default policy is quarterly: Q2 starts 1 April
        voucher.Lines.Single(l => l.Kind == VoucherLineKind.Tax).VatLineId.ShouldBe(vat.Id);

        var post = await ctx.RunAsync<PostVoucherCommand, Result<PostVoucherOutcome>>(new PostVoucherCommand(saved.Value.Id, true));
        post.IsSuccess.ShouldBeTrue(post.Error?.Message);
        post.Value.Posted.ShouldBeTrue();
        (await ctx.CountAsync("select count(*) from ledger_entry")).ShouldBe(6);
        (await ctx.CountAsync("select count(*) from voucher where parent_voucher_id is not null")).ShouldBe(0);
    }

    [Fact]
    public async Task Payment_on_entry_generates_a_payment_that_settles_the_debt_and_follows_the_invoice()
    {
        await using var ctx = await CreateAsync();

        var saved = await ctx.RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(Purchase(ctx, PaymentMethod.Cash, 1_200_000m));
        saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
        (await ctx.CountAsync("select count(*) from voucher where is_auto_generated and parent_voucher_id is not null and type = 'CashPayment'")).ShouldBe(1);

        // Saving again rebuilds the generated payment and keeps its number.
        var number = await ctx.Pg.ScalarAsync<string>(ctx.Database, "select number from voucher where is_auto_generated");
        var again = await ctx.RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(Purchase(ctx, PaymentMethod.Cash, 1_000_000m, saved.Value.Id, saved.Value.RowVersion));
        again.IsSuccess.ShouldBeTrue(again.Error?.Message);
        (await ctx.CountAsync("select count(*) from voucher where is_auto_generated")).ShouldBe(1);
        (await ctx.Pg.ScalarAsync<string>(ctx.Database, "select number from voucher where is_auto_generated")).ShouldBe(number);

        var post = await ctx.RunAsync<PostVoucherCommand, Result<PostVoucherOutcome>>(new PostVoucherCommand(saved.Value.Id, true));
        post.IsSuccess.ShouldBeTrue(post.Error?.Message);
        (await ctx.CountAsync("select count(*) from voucher where status = 'Posted'")).ShouldBe(2);
        (await ctx.Pg.ScalarAsync<decimal>(ctx.Database, "select sum(amount) from settlement where kind = 'AutoImmediate'")).ShouldBe(1_000_000m);
        (await ctx.CountAsync("select count(*) from ledger_entry")).ShouldBe(8);

        var unpost = await ctx.RunAsync<UnpostVoucherCommand, Result>(new UnpostVoucherCommand(saved.Value.Id));
        unpost.IsSuccess.ShouldBeTrue(unpost.Error?.Message);
        (await ctx.CountAsync("select count(*) from settlement")).ShouldBe(0);
        (await ctx.CountAsync("select count(*) from ledger_entry")).ShouldBe(0);
        (await ctx.CountAsync("select count(*) from voucher where status = 'Draft'")).ShouldBe(2);

        var delete = await ctx.RunAsync<DeleteVoucherCommand, Result>(new DeleteVoucherCommand(saved.Value.Id));
        delete.IsSuccess.ShouldBeTrue(delete.Error?.Message);
        (await ctx.CountAsync("select count(*) from voucher")).ShouldBe(0);
    }

    [Fact]
    public async Task A_sales_invoice_paid_by_cash_generates_a_receipt()
    {
        await using var ctx = await CreateAsync();

        var saved = await ctx.RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(new SaveInvoiceCommand(
            null, VoucherType.SalesInvoice, null, Day, Day, Day, ctx.Customer, "Bán dịch vụ",
            [new InvoiceLineInput(ctx.Revenue, 2_000_000m)],
            [Vat(VatDirection.Output, 2_000_000m, 8m)],
            PaymentMethod.Cash, null, 2_160_000m));
        saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
        (await ctx.CountAsync("select count(*) from voucher where type = 'CashReceipt' and is_auto_generated")).ShouldBe(1);

        var post = await ctx.RunAsync<PostVoucherCommand, Result<PostVoucherOutcome>>(new PostVoucherCommand(saved.Value.Id, true));
        post.IsSuccess.ShouldBeTrue(post.Error?.Message);
        (await ctx.Pg.ScalarAsync<decimal>(ctx.Database, "select sum(amount) from settlement")).ShouldBe(2_160_000m);
    }

    [Fact]
    public async Task A_line_discount_is_kept_on_the_voucher_and_only_the_net_amount_is_posted()
    {
        await using var ctx = await CreateAsync();

        var saved = await ctx.RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(new SaveInvoiceCommand(
            null, VoucherType.SalesInvoice, null, Day, Day, Day, ctx.Customer, "Bán có chiết khấu",
            [new InvoiceLineInput(ctx.Revenue, 900_000m, DiscountRate: 10m, DiscountAmount: 100_000m)],
            [Vat(VatDirection.Output, 900_000m, 10m)]));
        saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
        var posted = await ctx.RunAsync<PostVoucherCommand, Result<PostVoucherOutcome>>(new PostVoucherCommand(saved.Value.Id, true));
        posted.IsSuccess.ShouldBeTrue(posted.Error?.Message);

        var voucher = (await ctx.RunAsync<GetVoucherQuery, Result<VoucherDto>>(new GetVoucherQuery(saved.Value.Id))).Value;
        var line = voucher.Lines.Single(l => l.Kind == VoucherLineKind.Main);
        line.Amount.ShouldBe(900_000m);
        line.DiscountRate.ShouldBe(10m);
        line.DiscountAmount.ShouldBe(100_000m);
        voucher.TotalAmount.ShouldBe(990_000m);
        // Debits are the receivable only: 900.000 of goods and 90.000 of tax, nothing on 521.
        (await ctx.CountAsync("select coalesce(sum(amount), 0)::bigint from ledger_entry where side = 'Debit'")).ShouldBe(990_000);
    }

    [Fact]
    public async Task Invoices_reject_vat_lines_that_do_not_match_the_goods_or_the_direction()
    {
        await using var ctx = await CreateAsync();

        var mismatch = Purchase(ctx) with { VatLines = [Vat(VatDirection.Input, 1_000_000m, 10m)] };
        (await ctx.RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(mismatch)).Error!.Code.ShouldBe("invoice.vat_goods_mismatch");

        var wrongDirection = Purchase(ctx) with { VatLines = [Vat(VatDirection.Output, 1_500_000m, 10m)] };
        (await ctx.RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(wrongDirection)).Error!.Code.ShouldBe("invoice.vat_direction");

        (await ctx.CountAsync("select count(*) from voucher")).ShouldBe(0);
    }

    private static SaveAdjustmentCommand Return(VoucherType type, Guid original, VatDirection direction, decimal goods, AdjustmentKind kind = AdjustmentKind.Return) =>
        new(null, type, null, Day, Day, Day, original, kind, "Trả lại",
            [new AdjustmentLineInput(null, goods)], [Vat(direction, goods, 10m)]);

    private static async Task<Guid> PostedAsync(Context ctx, SaveInvoiceCommand command)
    {
        var saved = await ctx.RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(command);
        saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
        var post = await ctx.RunAsync<PostVoucherCommand, Result<PostVoucherOutcome>>(new PostVoucherCommand(saved.Value.Id, true));
        post.IsSuccess.ShouldBeTrue(post.Error?.Message);
        return saved.Value.Id;
    }

    [Theory]
    [InlineData("TT133")]
    [InlineData("TT200")]
    [InlineData("TT99")]
    public async Task A_sales_return_reduces_the_original_invoice_debt_and_goes_away_when_unposted(string regime)
    {
        await using var ctx = await CreateAsync(regime);
        var invoice = await PostedAsync(ctx, new SaveInvoiceCommand(
            null, VoucherType.SalesInvoice, null, Day, Day, Day, ctx.Customer, "Bán",
            [new InvoiceLineInput(ctx.Revenue, 2_000_000m)], [Vat(VatDirection.Output, 2_000_000m, 10m)]));

        var saved = await ctx.RunAsync<SaveAdjustmentCommand, Result<SavedVoucher>>(Return(VoucherType.SalesAdjustment, invoice, VatDirection.Output, 500_000m));
        saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
        var post = await ctx.RunAsync<PostVoucherCommand, Result<PostVoucherOutcome>>(new PostVoucherCommand(saved.Value.Id, true));
        post.IsSuccess.ShouldBeTrue(post.Error?.Message);
        (await ctx.Pg.ScalarAsync<decimal>(ctx.Database, "select sum(amount) from settlement where kind = 'Adjustment'")).ShouldBe(550_000m);

        var tooMuch = await ctx.RunAsync<SaveAdjustmentCommand, Result<SavedVoucher>>(Return(VoucherType.SalesAdjustment, invoice, VatDirection.Output, 1_600_000m));
        tooMuch.Error!.Code.ShouldBe("adjustment.exceeds_original");

        // The original cannot be unposted while the return is settled against it.
        (await ctx.RunAsync<UnpostVoucherCommand, Result>(new UnpostVoucherCommand(invoice))).Error!.Code.ShouldBe("voucher.settled");
        var unpost = await ctx.RunAsync<UnpostVoucherCommand, Result>(new UnpostVoucherCommand(saved.Value.Id));
        unpost.IsSuccess.ShouldBeTrue(unpost.Error?.Message);
        (await ctx.CountAsync("select count(*) from settlement")).ShouldBe(0);
    }

    [Fact]
    public async Task A_paid_invoice_cannot_be_unposted_while_a_posted_return_points_at_it()
    {
        await using var ctx = await CreateAsync();
        var invoice = await PostedAsync(ctx, Purchase(ctx, PaymentMethod.Cash, 1_650_000m));
        var back = await ctx.RunAsync<SaveAdjustmentCommand, Result<SavedVoucher>>(Return(VoucherType.PurchaseAdjustment, invoice, VatDirection.Input, 200_000m));
        back.IsSuccess.ShouldBeTrue(back.Error?.Message);
        (await ctx.RunAsync<PostVoucherCommand, Result<PostVoucherOutcome>>(new PostVoucherCommand(back.Value.Id, true))).IsSuccess.ShouldBeTrue();
        (await ctx.CountAsync("select count(*) from settlement where kind = 'Adjustment'")).ShouldBe(0);

        // Refused as a whole: the payment and its settlement stay too.
        (await ctx.RunAsync<UnpostVoucherCommand, Result>(new UnpostVoucherCommand(invoice))).Error!.Code.ShouldBe("voucher.has_adjustments");
        (await ctx.CountAsync("select count(*) from voucher where status = 'Posted'")).ShouldBe(3);
        (await ctx.Pg.ScalarAsync<decimal>(ctx.Database, "select sum(amount) from settlement")).ShouldBe(1_650_000m);

        (await ctx.RunAsync<UnpostVoucherCommand, Result>(new UnpostVoucherCommand(back.Value.Id))).IsSuccess.ShouldBeTrue();
        (await ctx.RunAsync<UnpostVoucherCommand, Result>(new UnpostVoucherCommand(invoice))).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Posting_warns_about_missing_vat_lines_and_cash_below_zero()
    {
        await using var ctx = await CreateAsync();
        async Task<PostVoucherOutcome> TryPostAsync(SaveInvoiceCommand command)
        {
            var saved = await ctx.RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(command);
            saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
            var outcome = await ctx.RunAsync<PostVoucherCommand, Result<PostVoucherOutcome>>(new PostVoucherCommand(saved.Value.Id));
            outcome.IsSuccess.ShouldBeTrue(outcome.Error?.Message);
            return outcome.Value;
        }

        (await TryPostAsync(Purchase(ctx))).Posted.ShouldBeTrue();
        var noVat = await TryPostAsync(Purchase(ctx) with { VatLines = [] });
        noVat.Posted.ShouldBeFalse();
        noVat.Warnings.Single().Code.ShouldBe("invoice.no_vat_lines");

        // The payment generated for the invoice counts, and so does cash that only comes in later.
        (await TryPostAsync(Purchase(ctx, PaymentMethod.Cash, 1_000_000m))).Warnings.Single().Code.ShouldBe("cash.negative");
        SaveInvoiceCommand CashSale(DateOnly day) => new(
            null, VoucherType.SalesInvoice, null, day, day, day, ctx.Customer, "Bán", [new InvoiceLineInput(ctx.Revenue, 2_000_000m)],
            [Vat(VatDirection.Output, 2_000_000m, 10m)], PaymentMethod.Cash, null, 2_200_000m);
        await PostedAsync(ctx, CashSale(Day.AddDays(1)));
        (await TryPostAsync(Purchase(ctx, PaymentMethod.Cash, 1_000_000m))).Posted.ShouldBeFalse();
        await PostedAsync(ctx, CashSale(Day.AddDays(-1)));
        (await TryPostAsync(Purchase(ctx, PaymentMethod.Cash, 1_000_000m))).Posted.ShouldBeTrue();
    }

    [Fact]
    public async Task A_repeated_sales_invoice_number_is_warned_about_for_any_customer()
    {
        await using var ctx = await CreateAsync();
        async Task<SavedVoucher> SaleAsync(Guid customer, string number)
        {
            var saved = await ctx.RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(new SaveInvoiceCommand(
                null, VoucherType.SalesInvoice, null, Day, Day, Day, customer, "Bán", [new InvoiceLineInput(ctx.Revenue, 2_000_000m)],
                [Vat(VatDirection.Output, 2_000_000m, 10m) with { InvoiceSeries = "1C26TAA", InvoiceNo = number }]));
            saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
            return saved.Value;
        }

        (await SaleAsync(ctx.Customer, "15")).Warnings.ShouldBeEmpty();
        (await SaleAsync(ctx.Customer, "16")).Warnings.ShouldBeEmpty();
        (await SaleAsync(ctx.Supplier, "15")).Warnings!.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Aging_uses_the_payment_term_of_the_group_when_the_partner_has_none()
    {
        await using var ctx = await CreateAsync();
        await PostedAsync(ctx, Purchase(ctx));
        var group = await ctx.RunAsync<SavePartnerGroupCommand, Result<PartnerGroupDto>>(
            new SavePartnerGroupCommand(null, PartnerRoleType.Supplier, "NCC30", "Nhà cung cấp 30 ngày", null, new GroupDefaults(PaymentTermDays: 30)));
        group.IsSuccess.ShouldBeTrue(group.Error?.Message);

        async Task<decimal> OverdueAsync() => (await ctx.RunAsync<GetDebtAgingQuery, Result<IReadOnlyList<DebtAgingRow>>>(
            new GetDebtAgingQuery(DebtSide.Payable, Day.AddDays(42)))).Value.Single().Overdue;
        (await OverdueAsync()).ShouldBe(0m);
        await ctx.CountAsync("with u as (update partner_role set group_id = (select id from partner_group where code = 'NCC30') where role = 'Supplier' returning 1) select count(*) from u");
        (await OverdueAsync()).ShouldBe(1_650_000m);
    }

    [Fact]
    public async Task Due_dates_credit_limits_and_the_direct_vat_method_are_warned_about_on_posting()
    {
        await using var ctx = await CreateAsync();
        SaveInvoiceCommand Sale(DateOnly date, decimal goods, DateOnly? due = null, decimal paid = 0m) => new(
            null, VoucherType.SalesInvoice, null, date, date, date, ctx.Customer, "Bán", [new InvoiceLineInput(ctx.Revenue, goods)],
            [Vat(VatDirection.Output, goods, 10m)], paid > 0m ? PaymentMethod.Cash : PaymentMethod.None, null, paid, DueDate: due);
        async Task<Guid> SavedAsync(SaveInvoiceCommand command)
        {
            var saved = await ctx.RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(command);
            saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
            return saved.Value.Id;
        }

        async Task<PostVoucherOutcome> TryPostAsync(Guid id)
        {
            var outcome = await ctx.RunAsync<PostVoucherCommand, Result<PostVoucherOutcome>>(new PostVoucherCommand(id));
            outcome.IsSuccess.ShouldBeTrue(outcome.Error?.Message);
            return outcome.Value;
        }

        async Task<decimal> OverdueAsync(int days) => (await ctx.RunAsync<GetDebtAgingQuery, Result<IReadOnlyList<DebtAgingRow>>>(
            new GetDebtAgingQuery(DebtSide.Receivable, Day.AddDays(days)))).Value.Single().Overdue;
        Task<long> CustomerRoleAsync(string set) => ctx.CountAsync(
            $"with u as (update partner_role set {set} where partner_id = '{ctx.Customer}' and role = 'Customer' returning 1) select count(*) from u");

        (await ctx.RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(Sale(Day, 1_000_000m, Day.AddDays(-1))))
            .Error!.Code.ShouldBe("voucher.due_date_invalid");

        // Without a term, only an invoice with its own due date gets overdue.
        var first = await SavedAsync(Sale(Day, 1_000_000m, Day.AddDays(10))); // 1.100.000
        (await TryPostAsync(first)).Posted.ShouldBeTrue();
        (await ctx.RunAsync<GetVoucherQuery, Result<VoucherDto>>(new GetVoucherQuery(first))).Value.DueDate.ShouldBe(Day.AddDays(10));
        (await TryPostAsync(await SavedAsync(Sale(Day, 2_000_000m)))).Posted.ShouldBeTrue(); // 2.200.000, follows the term
        (await TryPostAsync(await SavedAsync(Sale(Day, 100_000m, Day.AddDays(60))))).Posted.ShouldBeTrue(); // 110.000
        (await OverdueAsync(10)).ShouldBe(0m);
        (await OverdueAsync(11)).ShouldBe(1_100_000m);
        (await OverdueAsync(31)).ShouldBe(1_100_000m);

        (await CustomerRoleAsync("payment_term_days = 30")).ShouldBe(1);
        (await OverdueAsync(30)).ShouldBe(1_100_000m);
        (await OverdueAsync(31)).ShouldBe(3_300_000m); // the one due on day 60 is not overdue yet

        var late = await TryPostAsync(await SavedAsync(Sale(Day.AddDays(11), 1_000_000m)));
        late.Posted.ShouldBeFalse();
        late.Warnings.Single().Code.ShouldBe("debt.overdue");
        late.Warnings.Single().Message.ShouldContain("1.100.000");

        // Limit of the customer: 3.410.000 owed plus 1.100.000 is exactly at it.
        (await CustomerRoleAsync("credit_limit = 4510000")).ShouldBe(1);
        (await TryPostAsync(await SavedAsync(Sale(Day, 1_000_000m)))).Posted.ShouldBeTrue();
        var over = await TryPostAsync(await SavedAsync(Sale(Day, 1_000_000m)));
        over.Posted.ShouldBeFalse();
        over.Warnings.Single().Code.ShouldBe("debt.over_limit");
        over.Warnings.Single().Message.ShouldContain("5.610.000");
        over.Warnings.Single().Message.ShouldContain("1.100.000");

        // What is paid on entry is not new debt.
        (await TryPostAsync(await SavedAsync(Sale(Day, 1_000_000m, paid: 1_100_000m)))).Posted.ShouldBeTrue();
        (await TryPostAsync(await SavedAsync(Sale(Day, 1_000_000m, paid: 100_000m)))).Warnings.Single().Code.ShouldBe("debt.over_limit");

        // Without a limit of its own the customer has the one of the group.
        var group = await ctx.RunAsync<SavePartnerGroupCommand, Result<PartnerGroupDto>>(
            new SavePartnerGroupCommand(null, PartnerRoleType.Customer, "KH5", "Khách hạn mức 5 triệu", null, new GroupDefaults(CreditLimit: 5_000_000m)));
        group.IsSuccess.ShouldBeTrue(group.Error?.Message);
        (await CustomerRoleAsync("credit_limit = null, group_id = (select id from partner_group where code = 'KH5')")).ShouldBe(1);
        var draft = await SavedAsync(Sale(Day, 1_000_000m));
        var byGroup = await TryPostAsync(draft);
        byGroup.Warnings.Single().Code.ShouldBe("debt.over_limit");
        byGroup.Warnings.Single().Message.ShouldContain("610.000");
        (await ctx.RunAsync<PreviewVoucherQuery, Result<VoucherPreview>>(new PreviewVoucherQuery(draft))).Value
            .Warnings.ShouldContain(w => w.Code == "debt.over_limit");

        // A dataset on the direct method: tax split off is warned about, an invoice without VAT lines is not.
        var purchase = await PostedAsync(ctx, Purchase(ctx));
        (await ctx.CountAsync("with u as (update accounting_policy set value = 'DirectOnRevenue' where kind = 'VatMethod' returning 1) select count(*) from u"))
            .ShouldBeGreaterThan(0);
        (await TryPostAsync(await SavedAsync(Purchase(ctx)))).Warnings.Single().Code.ShouldBe("invoice.direct_vat");
        (await TryPostAsync(await SavedAsync(Purchase(ctx) with { VatLines = [] }))).Posted.ShouldBeTrue();
        var back = await ctx.RunAsync<SaveAdjustmentCommand, Result<SavedVoucher>>(Return(VoucherType.PurchaseAdjustment, purchase, VatDirection.Input, 200_000m));
        back.IsSuccess.ShouldBeTrue(back.Error?.Message);
        (await TryPostAsync(back.Value.Id)).Warnings.Single().Code.ShouldBe("invoice.direct_vat");
    }

    [Fact]
    public async Task A_purchase_return_and_a_payment_discount_both_reduce_the_supplier_debt()
    {
        await using var ctx = await CreateAsync();
        var invoice = await PostedAsync(ctx, Purchase(ctx));

        var saved = await ctx.RunAsync<SaveAdjustmentCommand, Result<SavedVoucher>>(Return(VoucherType.PurchaseAdjustment, invoice, VatDirection.Input, 500_000m));
        saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
        var post = await ctx.RunAsync<PostVoucherCommand, Result<PostVoucherOutcome>>(new PostVoucherCommand(saved.Value.Id, true));
        post.IsSuccess.ShouldBeTrue(post.Error?.Message);

        // The 1.000.000 line had 550.000 taken off by the return, leaving 450.000 open.
        var entry = await ctx.Pg.ScalarAsync<Guid>(ctx.Database,
            "select e.id from ledger_entry e join account a on a.id = e.account_id where a.number = '331' and e.side = 'Credit' order by e.seq limit 1");
        var tooMuch = await ctx.RunAsync<ApplyPaymentDiscountCommand, Result<SavedVoucher>>(new ApplyPaymentDiscountCommand(entry, 450_001m, Day));
        tooMuch.Error!.Code.ShouldBe("discount.exceeds_open");
        var discount = await ctx.RunAsync<ApplyPaymentDiscountCommand, Result<SavedVoucher>>(new ApplyPaymentDiscountCommand(entry, 20_000m, Day));
        discount.IsSuccess.ShouldBeTrue(discount.Error?.Message);
        (await ctx.Pg.ScalarAsync<decimal>(ctx.Database, "select sum(amount) from settlement")).ShouldBe(570_000m);
        (await ctx.CountAsync("select count(*) from ledger_entry e join account a on a.id = e.account_id where a.number = '515' and e.side = 'Credit'")).ShouldBe(1);
    }

    [Theory]
    [InlineData("TT133")]
    [InlineData("TT200")]
    [InlineData("TT99")]
    public async Task Closing_the_vat_period_offsets_the_smaller_of_input_and_output_tax_once(string regime)
    {
        await using var ctx = await CreateAsync(regime);
        await PostedAsync(ctx, Purchase(ctx)); // input 150.000
        await PostedAsync(ctx, new SaveInvoiceCommand(
            null, VoucherType.SalesInvoice, null, Day, Day, Day, ctx.Customer, "Bán",
            [new InvoiceLineInput(ctx.Revenue, 2_000_000m)], [Vat(VatDirection.Output, 2_000_000m, 10m)])); // output 200.000

        var preview = (await ctx.RunAsync<GetVatClosingQuery, Result<VatClosingDto>>(new GetVatClosingQuery(Day))).Value;
        preview.PeriodStart.ShouldBe(new DateOnly(2026, 4, 1));
        preview.PeriodEnd.ShouldBe(new DateOnly(2026, 6, 30));
        preview.InputBalance.ShouldBe(150_000m);
        preview.OutputBalance.ShouldBe(200_000m);
        preview.OffsetAmount.ShouldBe(150_000m);

        var closed = await ctx.RunAsync<CloseVatCommand, Result<SavedVoucher>>(new CloseVatCommand(Day));
        closed.IsSuccess.ShouldBeTrue(closed.Error?.Message);
        var after = (await ctx.RunAsync<GetVatClosingQuery, Result<VatClosingDto>>(new GetVatClosingQuery(Day))).Value;
        after.InputBalance.ShouldBe(0m);
        after.OutputBalance.ShouldBe(50_000m);
        (await ctx.RunAsync<CloseVatCommand, Result<SavedVoucher>>(new CloseVatCommand(Day))).Error!.Code.ShouldBe("vat_closing.exists");
        (await ctx.RunAsync<CloseVatCommand, Result<SavedVoucher>>(new CloseVatCommand(new DateOnly(2026, 2, 1)))).Error!.Code.ShouldBe("vat_closing.exists");
    }

    [Fact]
    public async Task Vat_listings_aging_and_debt_summary_follow_the_posted_vouchers()
    {
        await using var ctx = await CreateAsync();
        var invoice = await PostedAsync(ctx, Purchase(ctx, PaymentMethod.Cash, 650_000m)); // 1.650.000, 650.000 paid
        var back = await ctx.RunAsync<SaveAdjustmentCommand, Result<SavedVoucher>>(Return(VoucherType.PurchaseAdjustment, invoice, VatDirection.Input, 200_000m));
        back.IsSuccess.ShouldBeTrue(back.Error?.Message);
        (await ctx.RunAsync<PostVoucherCommand, Result<PostVoucherOutcome>>(new PostVoucherCommand(back.Value.Id, true))).IsSuccess.ShouldBeTrue();
        (await ctx.RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(Purchase(ctx))).IsSuccess.ShouldBeTrue(); // a draft is left out

        var listing = (await ctx.RunAsync<GetVatListingQuery, Result<VatListing>>(
            new GetVatListingQuery(VatDirection.Input, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 1)))).Value;
        listing.Rows.Count.ShouldBe(2);
        listing.TotalGoods.ShouldBe(1_300_000m);
        listing.TotalVat.ShouldBe(130_000m);
        (await ctx.RunAsync<GetVatListingQuery, Result<VatListing>>(
            new GetVatListingQuery(VatDirection.Output, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)))).Value.Rows.ShouldBeEmpty();

        // 1.650.000 - 650.000 paid - 220.000 returned = 780.000, 42 days after the invoice date.
        var aging = (await ctx.RunAsync<GetDebtAgingQuery, Result<IReadOnlyList<DebtAgingRow>>>(
            new GetDebtAgingQuery(DebtSide.Payable, Day.AddDays(42)))).Value.Single();
        aging.From31To60.ShouldBe(780_000m);
        aging.Balance.ShouldBe(780_000m);

        var summary = (await ctx.RunAsync<GetDebtSummaryQuery, Result<IReadOnlyList<DebtSummaryRow>>>(
            new GetDebtSummaryQuery(DebtSide.Payable, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)))).Value.Single();
        summary.Increase.ShouldBe(1_650_000m);
        summary.Decrease.ShouldBe(870_000m);
        summary.Closing.ShouldBe(780_000m);
    }
}
