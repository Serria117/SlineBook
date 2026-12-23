using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Catalogs;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Inventory;
using SlineBook.Application.Invoices;
using SlineBook.Application.Partners;
using SlineBook.Application.Vouchers;
using SlineBook.Domain.Catalogs;
using SlineBook.Domain.Partners;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Infrastructure.Tests;

/// <summary>Round 3A (ADR-053): stock receipts and issues on posting, cost of goods sold, negative stock.</summary>
public sealed class StockTests
{
    private static readonly DateOnly Day = new(2026, 5, 10);

    [Fact]
    public async Task Posting_moves_stock_books_cost_of_goods_and_guards_negative_stock()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = await PostgresFixture.CreateAsync();
        await pg.SignInAsAdminAsync();
        var taxCode = "7" + RandomNumberGenerator.GetInt32(100_000_000, 999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var company = await pg.Get<ICommandHandler<CreateCompanyCommand, Result<CompanyOption>>>()
            .HandleAsync(new CreateCompanyCommand("Công ty kho", taxCode, null), ct);
        var created = await pg.Get<ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>>>()
            .HandleAsync(new CreateDatasetCommand(company.Value.Id, "Dữ liệu kho", "TT200", new DateOnly(2026, 1, 1)), ct);
        created.IsSuccess.ShouldBeTrue(created.Error?.Message);
        pg.Track(created.Value.DatabaseName);
        var session = (await pg.Get<IQueryHandler<OpenDatasetQuery, Result<DatasetSession>>>()
            .HandleAsync(new OpenDatasetQuery(created.Value.DatasetId, 2026), ct)).Value;

        async Task<TResult> RunAsync<TCommand, TResult>(TCommand command)
        {
            await using var scope = pg.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IDatasetContext>().Open(session);
            var handler = scope.ServiceProvider.GetService<ICommandHandler<TCommand, TResult>>();
            return handler is not null
                ? await handler.HandleAsync(command, ct)
                : await scope.ServiceProvider.GetRequiredService<IQueryHandler<TCommand, TResult>>().HandleAsync(command, ct);
        }

        async Task<Guid> PartnerAsync(string name, PartnerRoleType role)
        {
            var saved = await RunAsync<SavePartnerCommand, Result<SavedPartner>>(
                new SavePartnerCommand(null, null, true, PartnerKind.Organization, new PartnerInfo(name), [new PartnerRoleSettings(role, null)]));
            saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
            return saved.Value.Id;
        }

        async Task<Guid> LeafAsync(string prefix) => await pg.ScalarAsync<Guid>(
            session.DatabaseName,
            $"select a.id from account a where a.number like '{prefix}%' and a.is_active and not exists (select 1 from account c where c.parent_id = a.id) order by a.number limit 1");

        Task<decimal> CostBookedAsync() => pg.ScalarAsync<decimal>(
            session.DatabaseName,
            "select coalesce(sum(e.amount), 0) from ledger_entry e join account a on a.id = e.account_id where a.number like '632%' and e.side = 'Debit'");

        var supplier = await PartnerAsync("Nhà cung cấp A", PartnerRoleType.Supplier);
        var customer = await PartnerAsync("Khách hàng B", PartnerRoleType.Customer);
        var inventory = await LeafAsync("156");
        var revenue = await LeafAsync("5111");
        var warehouse = (await RunAsync<CreateCatalogItemCommand, Result<CatalogItemDto>>(new CreateCatalogItemCommand("warehouses", "K1", "Kho chính", null))).Value.Id;
        var item = await RunAsync<SaveItemCommand, Result<ItemDto>>(new SaveItemCommand(null, "H1", "Hàng 1", ItemKind.Goods, null, null, null, null, null));
        item.IsSuccess.ShouldBeTrue(item.Error?.Message);

        async Task<Guid> SaveAsync(VoucherType type, DateOnly date, decimal quantity, decimal price)
        {
            var purchase = type == VoucherType.PurchaseInvoice;
            var saved = await RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(new SaveInvoiceCommand(
                null, type, null, date, date, date, purchase ? supplier : customer, "Kho",
                [new InvoiceLineInput(purchase ? inventory : revenue, quantity * price, ItemId: item.Value.Id, Quantity: quantity, UnitPrice: price, WarehouseId: warehouse)],
                []));
            saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
            return saved.Value.Id;
        }

        Task<Result<PostVoucherOutcome>> PostAsync(Guid id, bool confirm = false) =>
            RunAsync<PostVoucherCommand, Result<PostVoucherOutcome>>(new PostVoucherCommand(id, confirm));

        async Task PostOkAsync(Guid id)
        {
            var posted = await PostAsync(id, true);
            posted.IsSuccess.ShouldBeTrue(posted.Error?.Message);
        }

        await PostOkAsync(await SaveAsync(VoucherType.PurchaseInvoice, Day, 10m, 100_000m));
        var sale = await SaveAsync(VoucherType.SalesInvoice, Day.AddDays(1), 4m, 300_000m);

        // The preview of the draft shows the cost posting will book, and writes nothing.
        var preview = (await RunAsync<PreviewVoucherQuery, Result<VoucherPreview>>(new PreviewVoucherQuery(sale))).Value;
        preview.Errors.ShouldBeEmpty();
        preview.HasEstimatedCost.ShouldBeTrue();
        preview.Entries.Single(e => e.IsDebit && e.AccountNumber.StartsWith("632", StringComparison.Ordinal)).Amount.ShouldBe(400_000m);
        (await CostBookedAsync()).ShouldBe(0m);
        await PostOkAsync(sale);
        (await CostBookedAsync()).ShouldBe(400_000m);
        var after = (await RunAsync<PreviewVoucherQuery, Result<VoucherPreview>>(new PreviewVoucherQuery(sale))).Value;
        after.HasEstimatedCost.ShouldBeFalse();
        after.Entries.Count(e => e.IsDebit && e.AccountNumber.StartsWith("632", StringComparison.Ordinal)).ShouldBe(1);

        // A later receipt of the same month changes the period average once it is calculated.
        await PostOkAsync(await SaveAsync(VoucherType.PurchaseInvoice, Day.AddDays(2), 10m, 200_000m));
        var calculated = await RunAsync<CalculateStockCostCommand, Result<StockCostResult>>(new CalculateStockCostCommand(2026, 5));
        calculated.IsSuccess.ShouldBeTrue(calculated.Error?.Message);
        (await CostBookedAsync()).ShouldBe(600_000m);

        var tooMuch = await SaveAsync(VoucherType.SalesInvoice, Day.AddDays(3), 100m, 300_000m);
        var blocked = await PostAsync(tooMuch);
        blocked.IsFailure.ShouldBeTrue();
        blocked.Error!.Code.ShouldBe("stock.negative");
        (await RunAsync<PreviewVoucherQuery, Result<VoucherPreview>>(new PreviewVoucherQuery(tooMuch))).Value
            .Errors.ShouldContain(e => e.Code == "stock.negative");

        (await RunAsync<SetStockSettingsCommand, Result>(new SetStockSettingsCommand(true))).IsSuccess.ShouldBeTrue();
        var warned = await PostAsync(tooMuch);
        warned.Value.Posted.ShouldBeFalse();
        warned.Value.Warnings.ShouldContain(w => w.Code == "stock.negative");
        await PostOkAsync(tooMuch);

        foreach (var id in new[] { tooMuch, sale })
        {
            var unposted = await RunAsync<UnpostVoucherCommand, Result>(new UnpostVoucherCommand(id));
            unposted.IsSuccess.ShouldBeTrue(unposted.Error?.Message);
        }

        (await CostBookedAsync()).ShouldBe(0m);
        (await pg.ScalarAsync<long>(session.DatabaseName, "select count(*) from voucher_line where kind = 'Cost'")).ShouldBe(0);
        var summary = await RunAsync<StockSummaryQuery, Result<IReadOnlyList<StockSummaryRow>>>(new StockSummaryQuery(Day, Day.AddDays(10)));
        summary.Value.Single().ClosingQuantity.ShouldBe(20m);
        summary.Value.Single().ClosingAmount.ShouldBe(3_000_000m);

        // Reposting writes the cost again: provisional (stock at the sale date) until the month is calculated again.
        await PostOkAsync(sale);
        (await CostBookedAsync()).ShouldBe(400_000m);
        (await RunAsync<CalculateStockCostCommand, Result<StockCostResult>>(new CalculateStockCostCommand(2026, 5))).IsSuccess.ShouldBeTrue();
        (await CostBookedAsync()).ShouldBe(600_000m);

        // Goods sold past the warehouse book no cost: the user is told.
        var outside = await RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(new SaveInvoiceCommand(
            null, VoucherType.SalesInvoice, null, Day, Day, Day, customer, "Không qua kho", [new InvoiceLineInput(revenue, 100_000m)], []));
        outside.IsSuccess.ShouldBeTrue(outside.Error?.Message);
        (await PostAsync(outside.Value.Id)).Value.Warnings.ShouldContain(w => w.Code == "invoice.no_cost");
    }

    [Fact]
    public async Task Returning_purchased_goods_takes_them_out_of_stock_at_the_invoice_price()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = await PostgresFixture.CreateAsync();
        await pg.SignInAsAdminAsync();
        var taxCode = "7" + RandomNumberGenerator.GetInt32(100_000_000, 999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var company = await pg.Get<ICommandHandler<CreateCompanyCommand, Result<CompanyOption>>>()
            .HandleAsync(new CreateCompanyCommand("Công ty trả hàng", taxCode, null), ct);
        var created = await pg.Get<ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>>>()
            .HandleAsync(new CreateDatasetCommand(company.Value.Id, "Dữ liệu trả hàng", "TT200", new DateOnly(2026, 1, 1)), ct);
        created.IsSuccess.ShouldBeTrue(created.Error?.Message);
        pg.Track(created.Value.DatabaseName);
        var session = (await pg.Get<IQueryHandler<OpenDatasetQuery, Result<DatasetSession>>>()
            .HandleAsync(new OpenDatasetQuery(created.Value.DatasetId, 2026), ct)).Value;

        async Task<TResult> RunAsync<TCommand, TResult>(TCommand command)
        {
            await using var scope = pg.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IDatasetContext>().Open(session);
            var handler = scope.ServiceProvider.GetService<ICommandHandler<TCommand, TResult>>();
            return handler is not null
                ? await handler.HandleAsync(command, ct)
                : await scope.ServiceProvider.GetRequiredService<IQueryHandler<TCommand, TResult>>().HandleAsync(command, ct);
        }

        var supplier = (await RunAsync<SavePartnerCommand, Result<SavedPartner>>(new SavePartnerCommand(
            null, null, true, PartnerKind.Organization, new PartnerInfo("Nhà cung cấp A"), [new PartnerRoleSettings(PartnerRoleType.Supplier, null), new PartnerRoleSettings(PartnerRoleType.Customer, null)]))).Value.Id;
        var inventory = await pg.ScalarAsync<Guid>(
            session.DatabaseName,
            "select a.id from account a where a.number like '156%' and a.is_active and not exists (select 1 from account c where c.parent_id = a.id) order by a.number limit 1");
        var revenue = await pg.ScalarAsync<Guid>(
            session.DatabaseName,
            "select a.id from account a where a.number like '5111%' and a.is_active and not exists (select 1 from account c where c.parent_id = a.id) order by a.number limit 1");
        var warehouse = (await RunAsync<CreateCatalogItemCommand, Result<CatalogItemDto>>(new CreateCatalogItemCommand("warehouses", "K1", "Kho chính", null))).Value.Id;
        var item = (await RunAsync<SaveItemCommand, Result<ItemDto>>(new SaveItemCommand(null, "H1", "Hàng 1", ItemKind.Goods, null, null, null, null, null))).Value.Id;

        Task<Result<PostVoucherOutcome>> PostAsync(Guid id, bool confirm = false) =>
            RunAsync<PostVoucherCommand, Result<PostVoucherOutcome>>(new PostVoucherCommand(id, confirm));

        async Task PostOkAsync(Guid id)
        {
            var posted = await PostAsync(id, true);
            posted.IsSuccess.ShouldBeTrue(posted.Error?.Message);
        }

        async Task<Guid> TradeAsync(VoucherType type, DateOnly date, decimal quantity, decimal price)
        {
            var purchase = type == VoucherType.PurchaseInvoice;
            var saved = await RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(new SaveInvoiceCommand(
                null, type, null, date, date, date, supplier, "Kho",
                [new InvoiceLineInput(purchase ? inventory : revenue, quantity * price, ItemId: item, Quantity: quantity, UnitPrice: price, WarehouseId: warehouse)],
                []));
            saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
            await PostOkAsync(saved.Value.Id);
            return saved.Value.Id;
        }

        Task<Guid> LineOfAsync(Guid voucherId) => pg.ScalarAsync<Guid>(
            session.DatabaseName, $"select id from voucher_line where voucher_id = '{voucherId}' and kind = 'Main'");

        Task<Result<SavedVoucher>> ReturnAsync(Guid original, AdjustmentLineInput line) =>
            RunAsync<SaveAdjustmentCommand, Result<SavedVoucher>>(new SaveAdjustmentCommand(
                null, VoucherType.PurchaseAdjustment, null, Day.AddDays(3), Day.AddDays(3), null, original, AdjustmentKind.Return,
                "Trả hàng", [line], []));

        Task<decimal> BalanceAsync(string prefix) => pg.ScalarAsync<decimal>(
            session.DatabaseName,
            $"select coalesce(sum(case when e.side = 'Debit' then e.amount else -e.amount end), 0) from ledger_entry e join account a on a.id = e.account_id where a.number like '{prefix}%'");

        async Task StockShouldBeAsync(decimal quantity, decimal amount)
        {
            var summary = await RunAsync<StockSummaryQuery, Result<IReadOnlyList<StockSummaryRow>>>(new StockSummaryQuery(Day, Day.AddDays(10)));
            summary.Value.Single().ClosingQuantity.ShouldBe(quantity);
            summary.Value.Single().ClosingAmount.ShouldBe(amount);
            (await BalanceAsync("156")).ShouldBe(amount);
        }

        var cheap = await TradeAsync(VoucherType.PurchaseInvoice, Day, 10m, 100_000m);
        var dear = await TradeAsync(VoucherType.PurchaseInvoice, Day.AddDays(1), 10m, 200_000m);
        await TradeAsync(VoucherType.SalesInvoice, Day.AddDays(2), 10m, 300_000m);
        var dearLine = await LineOfAsync(dear);

        var tooMany = await ReturnAsync(dear, new AdjustmentLineInput(null, 2_000_000m, SourceLineId: dearLine, Quantity: 11m));
        tooMany.Error!.Code.ShouldBe("adjustment.quantity_exceeds");

        var saved = await ReturnAsync(dear, new AdjustmentLineInput(null, 2_000_000m, SourceLineId: dearLine, Quantity: 10m));
        saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
        var returned = saved.Value.Id;

        // 10 units worth 1,500,000 are left, so 500,000 of the invoice price goes back against cost of goods sold.
        var preview = (await RunAsync<PreviewVoucherQuery, Result<VoucherPreview>>(new PreviewVoucherQuery(returned))).Value;
        preview.Errors.ShouldBeEmpty();
        preview.HasEstimatedCost.ShouldBeTrue();
        preview.Entries.Single(e => !e.IsDebit && e.AccountNumber.StartsWith("632", StringComparison.Ordinal)).Amount.ShouldBe(500_000m);
        await StockShouldBeAsync(10m, 1_500_000m);

        await PostOkAsync(returned);
        await StockShouldBeAsync(0m, 0m);
        (await BalanceAsync("632")).ShouldBe(1_000_000m);

        // Nothing is left to send back.
        var empty = await ReturnAsync(cheap, new AdjustmentLineInput(null, 100_000m, SourceLineId: await LineOfAsync(cheap), Quantity: 1m));
        empty.IsSuccess.ShouldBeTrue(empty.Error?.Message);
        (await PostAsync(empty.Value.Id, true)).Error!.Code.ShouldBe("stock.negative");

        // Period average: the return leaves first at 2,000,000, the 10 sold share the other 1,000,000.
        var calculated = await RunAsync<CalculateStockCostCommand, Result<StockCostResult>>(new CalculateStockCostCommand(2026, 5));
        calculated.IsSuccess.ShouldBeTrue(calculated.Error?.Message);
        await StockShouldBeAsync(0m, 0m);
        (await BalanceAsync("632")).ShouldBe(1_000_000m);
        (await pg.ScalarAsync<long>(session.DatabaseName, $"select count(*) from voucher_line where voucher_id = '{returned}' and kind = 'Cost'")).ShouldBe(0);

        var unposted = await RunAsync<UnpostVoucherCommand, Result>(new UnpostVoucherCommand(returned));
        unposted.IsSuccess.ShouldBeTrue(unposted.Error?.Message);
        await StockShouldBeAsync(10m, 2_000_000m);

        // A line typed by hand on the goods account leaves the stock as it is: the user is told.
        var byHand = await ReturnAsync(cheap, new AdjustmentLineInput(inventory, 100_000m));
        byHand.IsSuccess.ShouldBeTrue(byHand.Error?.Message);
        (await PostAsync(byHand.Value.Id)).Value.Warnings.ShouldContain(w => w.Code == "stock.return_outside");
    }
}
