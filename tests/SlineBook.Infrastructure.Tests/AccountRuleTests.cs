using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Accounts;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Invoices;
using SlineBook.Application.Partners;
using SlineBook.Application.Security;
using SlineBook.Application.Vouchers;
using SlineBook.Domain.Partners;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Infrastructure.Tests;

/// <summary>ADR-066: the shared allowed-account lists, who may edit them and which saves they stop.</summary>
public sealed class AccountRuleTests
{
    private static readonly DateOnly Day = new(2026, 5, 20);

    private sealed class Context(PostgresFixture pg, DatasetSession session) : IAsyncDisposable
    {
        public PostgresFixture Pg { get; } = pg;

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

        public Task<Result> SaveRuleAsync(AccountRuleKind kind, params string[]? prefixes) =>
            RunAsync<SaveAccountRuleCommand, Result>(new SaveAccountRuleCommand(kind, prefixes));

        public async Task<AccountRules> RulesAsync() =>
            (await RunAsync<GetAccountRulesQuery, Result<AccountRules>>(new GetAccountRulesQuery())).Value;

        public async Task<Guid> AccountAsync(string prefix) => await Pg.ScalarAsync<Guid>(
            session.DatabaseName,
            $"select a.id from account a where a.number like '{prefix}%' and a.is_active and not exists (select 1 from account c where c.parent_id = a.id) order by a.number limit 1");

        public async Task<Guid> CustomerAsync()
        {
            var saved = await RunAsync<SavePartnerCommand, Result<SavedPartner>>(new SavePartnerCommand(
                null, null, true, PartnerKind.Organization, new PartnerInfo("Khách hàng"), [new PartnerRoleSettings(PartnerRoleType.Customer, null)]));
            saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
            return saved.Value.Id;
        }

        /// <summary>A receipt (cash debit) or payment (cash credit) with one line against <paramref name="counter"/>.</summary>
        public async Task<Result<SavedVoucher>> SaveCashAsync(VoucherType type, string counter)
        {
            var cash = await AccountAsync("111");
            var other = await AccountAsync(counter);
            var line = type == VoucherType.CashReceipt
                ? new VoucherLineInput(cash, other, 100_000m)
                : new VoucherLineInput(other, cash, 100_000m);
            return await RunAsync<SaveVoucherCommand, Result<SavedVoucher>>(
                new SaveVoucherCommand(null, type, null, new VoucherHeader(Day, Day), [line]));
        }

        public ValueTask DisposeAsync() => Pg.DisposeAsync();
    }

    private static async Task<Context> CreateAsync()
    {
        var pg = await PostgresFixture.CreateAsync();
        await pg.SignInAsAdminAsync();
        var ct = TestContext.Current.CancellationToken;
        var taxCode = "7" + RandomNumberGenerator.GetInt32(100_000_000, 999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var company = await pg.Get<ICommandHandler<CreateCompanyCommand, Result<CompanyOption>>>()
            .HandleAsync(new CreateCompanyCommand("Công ty cấu hình", taxCode, null), ct);
        var created = await pg.Get<ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>>>()
            .HandleAsync(new CreateDatasetCommand(company.Value.Id, "Dữ liệu cấu hình", "TT200", new DateOnly(2026, 1, 1)), ct);
        created.IsSuccess.ShouldBeTrue(created.Error?.Message);
        pg.Track(created.Value.DatabaseName);
        var session = (await pg.Get<IQueryHandler<OpenDatasetQuery, Result<DatasetSession>>>()
            .HandleAsync(new OpenDatasetQuery(created.Value.DatasetId, 2026), ct)).Value;
        return new Context(pg, session);
    }

    [Fact]
    public async Task An_edited_list_is_stored_and_restoring_brings_the_default_back()
    {
        await using var ctx = await CreateAsync();
        (await ctx.RulesAsync()).IsCustomized(AccountRuleKind.CashReceipt).ShouldBeFalse();

        (await ctx.SaveRuleAsync(AccountRuleKind.CashReceipt, " 711 ", "131", "711")).IsSuccess.ShouldBeTrue();
        var edited = await ctx.RulesAsync();
        edited.Prefixes(AccountRuleKind.CashReceipt).ShouldBe(["131", "711"]);
        edited.IsCustomized(AccountRuleKind.BankCredit).ShouldBeFalse();

        (await ctx.SaveRuleAsync(AccountRuleKind.CashReceipt, null)).IsSuccess.ShouldBeTrue();
        var restored = await ctx.RulesAsync();
        restored.IsCustomized(AccountRuleKind.CashReceipt).ShouldBeFalse();
        restored.Prefixes(AccountRuleKind.CashReceipt).ShouldBe(AccountRules.DefaultPrefixes(AccountRuleKind.CashReceipt));
    }

    [Fact]
    public async Task Saving_the_default_list_keeps_nothing_and_bad_lists_are_refused()
    {
        await using var ctx = await CreateAsync();

        var same = AccountRules.DefaultPrefixes(AccountRuleKind.SalesGoods).Reverse().ToArray();
        (await ctx.SaveRuleAsync(AccountRuleKind.SalesGoods, same)).IsSuccess.ShouldBeTrue();
        (await ctx.RulesAsync()).IsCustomized(AccountRuleKind.SalesGoods).ShouldBeFalse();

        (await ctx.SaveRuleAsync(AccountRuleKind.SalesGoods)).Error!.Code.ShouldBe("account_rule.empty");
        (await ctx.SaveRuleAsync(AccountRuleKind.SalesGoods, "5111", "51x")).Error!.Code.ShouldBe("account_rule.prefix_invalid");
        (await ctx.RulesAsync()).IsCustomized(AccountRuleKind.SalesGoods).ShouldBeFalse();
    }

    [Fact]
    public async Task Only_a_system_administrator_edits_the_lists()
    {
        await using var ctx = await CreateAsync();
        ctx.Pg.Get<ICurrentSession>().SignIn(new SignedInUser(Guid.CreateVersion7(), "ketoan", "Kế toán", IsSystemAdmin: false));

        (await ctx.SaveRuleAsync(AccountRuleKind.CashReceipt, "711")).Error!.Code.ShouldBe("auth.forbidden");
        (await ctx.RulesAsync()).IsCustomized(AccountRuleKind.CashReceipt).ShouldBeFalse();
    }

    [Fact]
    public async Task A_receipt_or_payment_outside_its_list_is_not_saved_until_the_list_allows_it()
    {
        await using var ctx = await CreateAsync();

        (await ctx.SaveCashAsync(VoucherType.CashReceipt, "515")).IsSuccess.ShouldBeTrue();
        (await ctx.SaveCashAsync(VoucherType.CashReceipt, "511")).Error!.Code.ShouldBe("voucher.account_not_allowed");
        (await ctx.SaveCashAsync(VoucherType.CashPayment, "642")).IsSuccess.ShouldBeTrue();
        (await ctx.SaveCashAsync(VoucherType.CashPayment, "156")).Error!.Code.ShouldBe("voucher.account_not_allowed");

        (await ctx.SaveRuleAsync(AccountRuleKind.CashPayment, "156")).IsSuccess.ShouldBeTrue();
        (await ctx.SaveCashAsync(VoucherType.CashPayment, "156")).IsSuccess.ShouldBeTrue();
        (await ctx.SaveCashAsync(VoucherType.CashPayment, "642")).Error!.Code.ShouldBe("voucher.account_not_allowed");
    }

    [Fact]
    public async Task A_sale_follows_the_list_and_its_generated_receipt_is_not_checked()
    {
        await using var ctx = await CreateAsync();
        var customer = await ctx.CustomerAsync();
        var revenue = await ctx.AccountAsync("5111");
        SaveInvoiceCommand Sale() => new(
            null, VoucherType.SalesInvoice, null, Day, Day, Day, customer, "Bán hàng",
            [new InvoiceLineInput(revenue, 1_000_000m, "Hàng A")], [],
            PaymentMethod.Cash, null, 1_000_000m, TradeKind: TradeKind.Goods);
        Task<Result<SavedVoucher>> SaveAsync() => ctx.RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(Sale());

        (await ctx.SaveRuleAsync(AccountRuleKind.SalesGoods, "5112")).IsSuccess.ShouldBeTrue();
        (await SaveAsync()).Error!.Code.ShouldBe("invoice.account_not_allowed");

        // The receipt for money taken at the sale credits 131, which the edited receipt list no longer offers.
        (await ctx.SaveRuleAsync(AccountRuleKind.SalesGoods, null)).IsSuccess.ShouldBeTrue();
        (await ctx.SaveRuleAsync(AccountRuleKind.CashReceipt, "711")).IsSuccess.ShouldBeTrue();
        var saved = await SaveAsync();
        saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
    }
}
