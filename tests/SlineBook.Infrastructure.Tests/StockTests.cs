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
using SlineBook.Domain.Policies;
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
        var books = await ReturnBooks.CreateAsync(pg, "Công ty trả hàng", ct);
        var (session, inventory) = (books.Session, books.Inventory);

        Task<Result<SavedVoucher>> ReturnAsync(Guid original, AdjustmentLineInput line) =>
            books.ReturnAsync(VoucherType.PurchaseAdjustment, original, line);

        var cheap = await books.TradeAsync(VoucherType.PurchaseInvoice, Day, 10m, 100_000m);
        var dear = await books.TradeAsync(VoucherType.PurchaseInvoice, Day.AddDays(1), 10m, 200_000m);
        await books.TradeAsync(VoucherType.SalesInvoice, Day.AddDays(2), 10m, 300_000m);
        var dearLine = await books.LineOfAsync(dear);

        var tooMany = await ReturnAsync(dear, new AdjustmentLineInput(null, 2_000_000m, SourceLineId: dearLine, Quantity: 11m));
        tooMany.Error!.Code.ShouldBe("adjustment.quantity_exceeds");

        var saved = await ReturnAsync(dear, new AdjustmentLineInput(null, 2_000_000m, SourceLineId: dearLine, Quantity: 10m));
        saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
        var returned = saved.Value.Id;

        // 10 units worth 1,500,000 are left, so 500,000 of the invoice price goes back against cost of goods sold.
        var preview = (await books.RunAsync<PreviewVoucherQuery, Result<VoucherPreview>>(new PreviewVoucherQuery(returned))).Value;
        preview.Errors.ShouldBeEmpty();
        preview.HasEstimatedCost.ShouldBeTrue();
        preview.Entries.Single(e => !e.IsDebit && e.AccountNumber.StartsWith("632", StringComparison.Ordinal)).Amount.ShouldBe(500_000m);
        await books.StockShouldBeAsync(10m, 1_500_000m);

        await books.PostOkAsync(returned);
        await books.StockShouldBeAsync(0m, 0m);
        (await books.BalanceAsync("632")).ShouldBe(1_000_000m);

        // Nothing is left to send back.
        var empty = await ReturnAsync(cheap, new AdjustmentLineInput(null, 100_000m, SourceLineId: await books.LineOfAsync(cheap), Quantity: 1m));
        empty.IsSuccess.ShouldBeTrue(empty.Error?.Message);
        (await books.PostAsync(empty.Value.Id, true)).Error!.Code.ShouldBe("stock.negative");

        // Period average: the return leaves first at 2,000,000, the 10 sold share the other 1,000,000.
        var calculated = await books.RunAsync<CalculateStockCostCommand, Result<StockCostResult>>(new CalculateStockCostCommand(2026, 5));
        calculated.IsSuccess.ShouldBeTrue(calculated.Error?.Message);
        await books.StockShouldBeAsync(0m, 0m);
        (await books.BalanceAsync("632")).ShouldBe(1_000_000m);
        (await pg.ScalarAsync<long>(session.DatabaseName, $"select count(*) from voucher_line where voucher_id = '{returned}' and kind = 'Cost'")).ShouldBe(0);

        var unposted = await books.RunAsync<UnpostVoucherCommand, Result>(new UnpostVoucherCommand(returned));
        unposted.IsSuccess.ShouldBeTrue(unposted.Error?.Message);
        await books.StockShouldBeAsync(10m, 2_000_000m);

        // A line typed by hand on the goods account leaves the stock as it is: the user is told.
        var byHand = await ReturnAsync(cheap, new AdjustmentLineInput(inventory, 100_000m));
        byHand.IsSuccess.ShouldBeTrue(byHand.Error?.Message);
        (await books.PostAsync(byHand.Value.Id)).Value.Warnings.ShouldContain(w => w.Code == "stock.return_outside");
    }

    [Fact]
    public async Task Goods_a_customer_returns_come_back_into_stock_at_the_cost_they_were_sold_at()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = await PostgresFixture.CreateAsync();
        var books = await ReturnBooks.CreateAsync(pg, "Công ty nhận hàng trả", ct);

        Task<Result<SavedVoucher>> ReturnAsync(Guid original, AdjustmentLineInput line) =>
            books.ReturnAsync(VoucherType.SalesAdjustment, original, line);

        async Task<VoucherPreview> PreviewAsync(Guid id) =>
            (await books.RunAsync<PreviewVoucherQuery, Result<VoucherPreview>>(new PreviewVoucherQuery(id))).Value;

        await books.TradeAsync(VoucherType.PurchaseInvoice, Day, 10m, 100_000m);
        var sale = await books.TradeAsync(VoucherType.SalesInvoice, Day.AddDays(1), 4m, 300_000m);
        var saleLine = await books.LineOfAsync(sale);

        var tooMany = await ReturnAsync(sale, new AdjustmentLineInput(null, 1_200_000m, SourceLineId: saleLine, Quantity: 5m));
        tooMany.Error!.Code.ShouldBe("adjustment.quantity_exceeds");

        var saved = await ReturnAsync(sale, new AdjustmentLineInput(null, 900_000m, SourceLineId: saleLine, Quantity: 3m));
        saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
        var returned = saved.Value.Id;

        // Three of the four units sold at a cost of 400,000 come back.
        var preview = await PreviewAsync(returned);
        preview.Errors.ShouldBeEmpty();
        preview.HasEstimatedCost.ShouldBeTrue();
        preview.Entries.Single(e => !e.IsDebit && e.AccountNumber.StartsWith("632", StringComparison.Ordinal)).Amount.ShouldBe(300_000m);
        preview.Entries.Single(e => e.IsDebit && e.AccountNumber.StartsWith("156", StringComparison.Ordinal)).Amount.ShouldBe(300_000m);
        await books.StockShouldBeAsync(6m, 600_000m);

        await books.PostOkAsync(returned);
        await books.StockShouldBeAsync(9m, 900_000m);
        (await books.BalanceAsync("632")).ShouldBe(100_000m);

        // A later purchase changes what the sale cost once the month is calculated, and the return follows.
        await books.TradeAsync(VoucherType.PurchaseInvoice, Day.AddDays(2), 10m, 200_000m);
        var calculated = await books.RunAsync<CalculateStockCostCommand, Result<StockCostResult>>(new CalculateStockCostCommand(2026, 5));
        calculated.IsSuccess.ShouldBeTrue(calculated.Error?.Message);
        calculated.Value.Issues.ShouldBe(1);
        await books.StockShouldBeAsync(19m, 2_850_000m);
        (await books.BalanceAsync("632")).ShouldBe(150_000m);

        var blocked = await books.RunAsync<UnpostVoucherCommand, Result>(new UnpostVoucherCommand(sale));
        blocked.Error!.Code.ShouldBe("voucher.settled");

        var unposted = await books.RunAsync<UnpostVoucherCommand, Result>(new UnpostVoucherCommand(returned));
        unposted.IsSuccess.ShouldBeTrue(unposted.Error?.Message);
        await books.StockShouldBeAsync(16m, 2_400_000m);
        (await books.BalanceAsync("632")).ShouldBe(600_000m);

        // A line typed by hand brings nothing back into stock: the user is told.
        var byHand = await ReturnAsync(sale, new AdjustmentLineInput(null, 100_000m));
        byHand.IsSuccess.ShouldBeTrue(byHand.Error?.Message);
        (await books.PostAsync(byHand.Value.Id)).Value.Warnings.ShouldContain(w => w.Code == "stock.return_outside");
    }

    [Fact]
    public async Task A_purchase_allowance_is_split_between_the_stock_and_the_cost_of_goods_sold()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = await PostgresFixture.CreateAsync();
        var books = await ReturnBooks.CreateAsync(pg, "Công ty được giảm giá", ct);

        Task<Result<SavedVoucher>> AllowanceAsync(Guid original, AdjustmentLineInput line) =>
            books.ReturnAsync(VoucherType.PurchaseAdjustment, original, line, AdjustmentKind.Allowance);

        async Task CalculateAsync()
        {
            var calculated = await books.RunAsync<CalculateStockCostCommand, Result<StockCostResult>>(new CalculateStockCostCommand(2026, 5));
            calculated.IsSuccess.ShouldBeTrue(calculated.Error?.Message);

            // The allowance moves no goods, so only the sale counts as an issue.
            calculated.Value.Issues.ShouldBe(1);
        }

        async Task UnpostAsync(Guid id)
        {
            var unposted = await books.RunAsync<UnpostVoucherCommand, Result>(new UnpostVoucherCommand(id));
            unposted.IsSuccess.ShouldBeTrue(unposted.Error?.Message);
        }

        var purchase = await books.TradeAsync(VoucherType.PurchaseInvoice, Day, 10m, 100_000m);
        await books.TradeAsync(VoucherType.SalesInvoice, Day.AddDays(1), 4m, 300_000m);
        var purchaseLine = await books.LineOfAsync(purchase);

        var tooMuch = await AllowanceAsync(purchase, new AdjustmentLineInput(null, 1_000_001m, SourceLineId: purchaseLine));
        tooMuch.Error!.Code.ShouldBe("adjustment.amount_exceeds");

        var saved = await AllowanceAsync(purchase, new AdjustmentLineInput(null, 200_000m, SourceLineId: purchaseLine));
        saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
        var allowance = saved.Value.Id;

        // The draft already claims 200,000 of the 1,000,000.
        var rest = await AllowanceAsync(purchase, new AdjustmentLineInput(null, 900_000m, SourceLineId: purchaseLine));
        rest.Error!.Code.ShouldBe("adjustment.amount_exceeds");

        // 6 of the 10 are on hand: 120,000 comes off the stock, the other 80,000 off the cost of the 4 sold.
        var preview = (await books.RunAsync<PreviewVoucherQuery, Result<VoucherPreview>>(new PreviewVoucherQuery(allowance))).Value;
        preview.Errors.ShouldBeEmpty();
        preview.HasEstimatedCost.ShouldBeTrue();
        preview.Entries.Single(e => !e.IsDebit && e.AccountNumber.StartsWith("156", StringComparison.Ordinal)).Amount.ShouldBe(200_000m);
        preview.Entries.Single(e => e.IsDebit && e.AccountNumber.StartsWith("156", StringComparison.Ordinal)).Amount.ShouldBe(80_000m);
        preview.Entries.Single(e => !e.IsDebit && e.AccountNumber.StartsWith("632", StringComparison.Ordinal)).Amount.ShouldBe(80_000m);
        await books.StockShouldBeAsync(6m, 600_000m);

        await books.PostOkAsync(allowance);
        await books.StockShouldBeAsync(6m, 480_000m);
        (await books.BalanceAsync("632")).ShouldBe(320_000m);
        (await books.RunAsync<UnpostVoucherCommand, Result>(new UnpostVoucherCommand(purchase))).Error!.Code.ShouldBe("voucher.settled");

        await UnpostAsync(allowance);
        await books.StockShouldBeAsync(6m, 600_000m);
        (await books.BalanceAsync("632")).ShouldBe(400_000m);
        await books.PostOkAsync(allowance);

        // Period average: bought in the same month, so all 200,000 goes into the average (80,000 a unit)
        // and the 4 sold cost 320,000; nothing is left to move to 632 on the allowance itself.
        await CalculateAsync();
        await books.StockShouldBeAsync(6m, 480_000m);
        (await books.BalanceAsync("632")).ShouldBe(320_000m);
        (await pg.ScalarAsync<long>(books.Session.DatabaseName, $"select count(*) from voucher_line where voucher_id = '{allowance}' and kind = 'Cost'")).ShouldBe(0);

        // The sale keeps its calculated cost until the month is calculated again.
        await UnpostAsync(allowance);
        await CalculateAsync();
        await books.StockShouldBeAsync(6m, 600_000m);
        (await books.BalanceAsync("632")).ShouldBe(400_000m);

        // A line typed by hand on the goods account leaves the stock value as it is: the user is told.
        var byHand = await AllowanceAsync(purchase, new AdjustmentLineInput(books.Inventory, 100_000m));
        byHand.IsSuccess.ShouldBeTrue(byHand.Error?.Message);
        (await books.PostAsync(byHand.Value.Id)).Value.Warnings.ShouldContain(w => w.Code == "stock.allowance_outside");
    }

    [Fact]
    public async Task Stock_vouchers_receive_at_a_typed_value_and_issue_at_cost_to_the_chosen_account()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = await PostgresFixture.CreateAsync();
        var books = await ReturnBooks.CreateAsync(
            pg, "Công ty phiếu kho", ct, new InitialPolicies(InventoryCosting: InventoryCostingMethod.MovingAverage));
        var surplus = await books.LeafAsync("3381");
        var workInProgress = await books.LeafAsync("154");
        var expense = await books.LeafAsync("642");

        Task<Result<SavedVoucher>> SaveAsync(VoucherType type, DateOnly date, params StockVoucherLineInput[] lines) =>
            books.RunAsync<SaveStockVoucherCommand, Result<SavedVoucher>>(new SaveStockVoucherCommand(
                null, type, null, date, date, books.Partner, "Kho khác", lines));

        StockVoucherLineInput Line(Guid account, decimal quantity, decimal amount = 0m, Guid? inventory = null) =>
            new(books.Item, null, null, quantity, books.Warehouse, account, amount, InventoryAccountId: inventory);

        async Task<Guid> SavedAsync(VoucherType type, DateOnly date, params StockVoucherLineInput[] lines)
        {
            var saved = await SaveAsync(type, date, lines);
            saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
            return saved.Value.Id;
        }

        async Task<VoucherDto> GetAsync(Guid id) => (await books.RunAsync<GetVoucherQuery, Result<VoucherDto>>(new GetVoucherQuery(id))).Value;

        async Task StockShouldBeAsync(decimal quantity, decimal amount)
        {
            var summary = await books.RunAsync<StockSummaryQuery, Result<IReadOnlyList<StockSummaryRow>>>(new StockSummaryQuery(Day, Day.AddDays(10)));
            summary.Value.Single().ClosingQuantity.ShouldBe(quantity);
            summary.Value.Single().ClosingAmount.ShouldBe(amount);
            (await books.BalanceAsync("156")).ShouldBe(amount);
        }

        // Only the stock form writes these vouchers, and goods on the stock card are not a counterpart.
        var generic = await books.RunAsync<SaveVoucherCommand, Result<SavedVoucher>>(new SaveVoucherCommand(
            null, VoucherType.StockReceipt, null, new VoucherHeader(Day, Day), [new VoucherLineInput(books.Inventory, workInProgress, 1m)]));
        generic.Error!.Code.ShouldBe("voucher.stock_form_only");
        var intoStock = await SaveAsync(VoucherType.StockReceipt, Day, Line(books.Inventory, 1m, 1_000m, books.Inventory));
        intoStock.Error!.Code.ShouldBe("stock_voucher.stock_account");
        var outToStock = await SaveAsync(VoucherType.StockIssue, Day, Line(books.Inventory, 1m));
        outToStock.Error!.Code.ShouldBe("stock_voucher.stock_account");

        // 10 units for 1.000.000 against 3381 and 10 units for 1.400.000 against 154: 20 units worth 2.400.000.
        var receipt = await SavedAsync(
            VoucherType.StockReceipt, Day,
            Line(surplus, 10m, 1_000_000m, books.Inventory),
            Line(workInProgress, 10m, 1_400_000m, books.Inventory));
        await books.PostOkAsync(receipt);
        (await GetAsync(receipt)).TotalAmount.ShouldBe(2_400_000m);
        (await books.BalanceAsync("3381")).ShouldBe(-1_000_000m);
        (await books.BalanceAsync("154")).ShouldBe(-1_400_000m);
        await StockShouldBeAsync(20m, 2_400_000m);

        // A draft issue of 5 units: nothing in the books and no total; the preview shows 5 × (2.400.000 / 20) = 600.000.
        var issue = await SavedAsync(VoucherType.StockIssue, Day.AddDays(2), Line(expense, 5m));
        (await GetAsync(issue)).TotalAmount.ShouldBe(0m);
        var preview = (await books.RunAsync<PreviewVoucherQuery, Result<VoucherPreview>>(new PreviewVoucherQuery(issue))).Value;
        preview.Errors.ShouldBeEmpty();
        preview.HasEstimatedCost.ShouldBeTrue();
        preview.Entries.Count.ShouldBe(2);
        preview.Entries.Single(e => e.IsDebit).AccountNumber.ShouldStartWith("642");
        preview.Entries.Single(e => e.IsDebit).Amount.ShouldBe(600_000m);

        // Posted: Nợ 642 / Có 156 600.000, and 2.400.000 - 600.000 = 1.800.000 left on 15 units.
        await books.PostOkAsync(issue);
        (await books.BalanceAsync("642")).ShouldBe(600_000m);
        (await GetAsync(issue)).TotalAmount.ShouldBe(600_000m);
        await StockShouldBeAsync(15m, 1_800_000m);

        // 16 units when 15 are left.
        var tooMuch = await SavedAsync(VoucherType.StockIssue, Day.AddDays(3), Line(expense, 16m));
        (await books.PostAsync(tooMuch, true)).Error!.Code.ShouldBe("stock.negative");

        // A receipt dated before the issue (10 units, 1.800.000): 30 units worth 4.200.000, so 140.000 a unit.
        // The issue becomes 5 × 140.000 = 700.000 and leaves 25 units worth 4.200.000 - 700.000 = 3.500.000.
        await books.PostOkAsync(await SavedAsync(VoucherType.StockReceipt, Day.AddDays(1), Line(workInProgress, 10m, 1_800_000m)));
        (await books.BalanceAsync("642")).ShouldBe(700_000m);
        (await GetAsync(issue)).TotalAmount.ShouldBe(700_000m);
        await StockShouldBeAsync(25m, 3_500_000m);

        // Unposted: no entry, no cost line, no total, and all 30 units are back.
        (await books.RunAsync<UnpostVoucherCommand, Result>(new UnpostVoucherCommand(issue))).IsSuccess.ShouldBeTrue();
        (await books.BalanceAsync("642")).ShouldBe(0m);
        (await GetAsync(issue)).TotalAmount.ShouldBe(0m);
        (await GetAsync(issue)).Lines.ShouldHaveSingleItem().Kind.ShouldBe(VoucherLineKind.StockIssue);
        await StockShouldBeAsync(30m, 4_200_000m);
        await books.PostOkAsync(issue);

        // Period average from here. A further receipt (10 units, 2.200.000) makes the month 40 units worth
        // 2.400.000 + 1.800.000 + 2.200.000 = 6.400.000, so 160.000 a unit once calculated: the issue is
        // 5 × 160.000 = 800.000 and 35 units worth 6.400.000 - 800.000 = 5.600.000 are left.
        await pg.ScalarAsync<string>(
            books.Session.DatabaseName, "update accounting_policy set value = 'PeriodAverage' where kind = 'InventoryCosting' returning value");
        await books.PostOkAsync(await SavedAsync(VoucherType.StockReceipt, Day.AddDays(4), Line(workInProgress, 10m, 2_200_000m)));
        (await GetAsync(issue)).TotalAmount.ShouldBe(700_000m);
        var calculated = await books.RunAsync<CalculateStockCostCommand, Result<StockCostResult>>(new CalculateStockCostCommand(Day.Year, Day.Month));
        calculated.IsSuccess.ShouldBeTrue(calculated.Error?.Message);
        calculated.Value.Issues.ShouldBe(1);
        (await GetAsync(issue)).TotalAmount.ShouldBe(800_000m);
        (await books.BalanceAsync("642")).ShouldBe(800_000m);
        await StockShouldBeAsync(35m, 5_600_000m);
    }

    private static Task<Result<SavedVoucher>> SaveTransferAsync(ReturnBooks books, DateOnly date, Guid to, decimal quantity) =>
        books.RunAsync<SaveStockTransferCommand, Result<SavedVoucher>>(new SaveStockTransferCommand(
            null, null, date, date, books.Warehouse, to, "Chuyển kho", [new StockTransferLineInput(books.Item, null, null, quantity)]));

    private static async Task<Guid> SavedTransferAsync(ReturnBooks books, DateOnly date, Guid to, decimal quantity)
    {
        var saved = await SaveTransferAsync(books, date, to, quantity);
        saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
        return saved.Value.Id;
    }

    private static async Task<VoucherDto> VoucherAsync(ReturnBooks books, Guid id) =>
        (await books.RunAsync<GetVoucherQuery, Result<VoucherDto>>(new GetVoucherQuery(id))).Value;

    private static async Task<VoucherPreview> PreviewOfAsync(ReturnBooks books, Guid id) =>
        (await books.RunAsync<PreviewVoucherQuery, Result<VoucherPreview>>(new PreviewVoucherQuery(id))).Value;

    /// <summary>Stock of the item in one warehouse; (0, 0) when it has no row.</summary>
    private static async Task<(decimal Quantity, decimal Amount)> StockOfAsync(ReturnBooks books, Guid warehouse)
    {
        var summary = await books.RunAsync<StockSummaryQuery, Result<IReadOnlyList<StockSummaryRow>>>(
            new StockSummaryQuery(Day, Day.AddDays(10), warehouse));
        return (summary.Value.Sum(r => r.ClosingQuantity), summary.Value.Sum(r => r.ClosingAmount));
    }

    /// <summary>Posted issue of the item from a warehouse to account 642.</summary>
    private static async Task<Guid> IssueFromAsync(ReturnBooks books, DateOnly date, Guid warehouse, decimal quantity)
    {
        var expense = await books.LeafAsync("642");
        var saved = await books.RunAsync<SaveStockVoucherCommand, Result<SavedVoucher>>(new SaveStockVoucherCommand(
            null, VoucherType.StockIssue, null, date, date, books.Partner, "Xuất dùng",
            [new StockVoucherLineInput(books.Item, null, null, quantity, warehouse, expense)]));
        saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
        await books.PostOkAsync(saved.Value.Id);
        return saved.Value.Id;
    }

    [Fact]
    public async Task A_transfer_on_the_same_account_moves_stock_and_books_nothing()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = await PostgresFixture.CreateAsync();
        var books = await ReturnBooks.CreateAsync(
            pg, "Công ty chuyển kho", ct, new InitialPolicies(InventoryCosting: InventoryCostingMethod.MovingAverage));
        var second = await books.AddWarehouseAsync("K2", "Kho phụ");
        await books.TradeAsync(VoucherType.PurchaseInvoice, Day, 10m, 100_000m);

        // Only the transfer form writes a transfer.
        var generic = await books.RunAsync<SaveVoucherCommand, Result<SavedVoucher>>(new SaveVoucherCommand(
            null, VoucherType.StockTransfer, null, new VoucherHeader(Day, Day), [new VoucherLineInput(books.Inventory, books.Inventory, 1m)]));
        generic.Error!.Code.ShouldBe("voucher.stock_form_only");
        var asStockVoucher = await books.RunAsync<SaveStockVoucherCommand, Result<SavedVoucher>>(new SaveStockVoucherCommand(
            null, VoucherType.StockTransfer, null, Day, Day, null, null,
            [new StockVoucherLineInput(books.Item, null, null, 1m, books.Warehouse, books.Inventory)]));
        asStockVoucher.Error!.Code.ShouldBe("stock_voucher.type_invalid");
        (await SaveTransferAsync(books, Day, books.Warehouse, 1m)).Error!.Code.ShouldBe("stock_voucher.same_warehouse");

        // 11 units when 10 are left.
        var tooMuch = await SavedTransferAsync(books, Day.AddDays(1), second, 11m);
        (await books.PostAsync(tooMuch, true)).Error!.Code.ShouldBe("stock.negative");

        // 4 of 10 units worth 1.000.000 are worth 400.000; the draft has no total and no entry.
        var transfer = await SavedTransferAsync(books, Day.AddDays(1), second, 4m);
        (await VoucherAsync(books, transfer)).TotalAmount.ShouldBe(0m);
        var preview = await PreviewOfAsync(books, transfer);
        preview.Errors.ShouldBeEmpty();
        preview.Entries.ShouldBeEmpty();
        preview.TransferValue.ShouldBe(400_000m);

        await books.PostOkAsync(transfer);
        var posted = await VoucherAsync(books, transfer);
        posted.TotalAmount.ShouldBe(400_000m);
        posted.Lines.Single().StockValue.ShouldBe(400_000m);
        posted.Lines.Single().ToWarehouseId.ShouldBe(second);
        (await pg.ScalarAsync<long>(books.Session.DatabaseName, $"select count(*) from ledger_entry where voucher_id = '{transfer}'"))
            .ShouldBe(0L);
        (await books.BalanceAsync("156")).ShouldBe(1_000_000m);
        (await StockOfAsync(books, books.Warehouse)).ShouldBe((6m, 600_000m));
        (await StockOfAsync(books, second)).ShouldBe((4m, 400_000m));

        var unposted = await books.RunAsync<UnpostVoucherCommand, Result>(new UnpostVoucherCommand(transfer));
        unposted.IsSuccess.ShouldBeTrue(unposted.Error?.Message);
        (await VoucherAsync(books, transfer)).TotalAmount.ShouldBe(0m);
        (await StockOfAsync(books, books.Warehouse)).ShouldBe((10m, 1_000_000m));
        (await StockOfAsync(books, second)).ShouldBe((0m, 0m));
    }

    [Fact]
    public async Task A_transfer_to_goods_kept_on_another_account_books_target_against_source()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = await PostgresFixture.CreateAsync();
        var books = await ReturnBooks.CreateAsync(
            pg, "Công ty chuyển khác TK", ct, new InitialPolicies(InventoryCosting: InventoryCostingMethod.MovingAverage));
        var second = await books.AddWarehouseAsync("K2", "Kho phụ");
        var materials = await books.LeafAsync("152");
        var surplus = await books.LeafAsync("3381");
        await books.TradeAsync(VoucherType.PurchaseInvoice, Day, 10m, 100_000m);

        // 5 units for 600.000 received on 152 in the second warehouse.
        var receipt = await books.RunAsync<SaveStockVoucherCommand, Result<SavedVoucher>>(new SaveStockVoucherCommand(
            null, VoucherType.StockReceipt, null, Day, Day, books.Partner, "Nhập thừa",
            [new StockVoucherLineInput(books.Item, null, null, 5m, second, surplus, 600_000m, InventoryAccountId: materials)]));
        receipt.IsSuccess.ShouldBeTrue(receipt.Error?.Message);
        await books.PostOkAsync(receipt.Value.Id);

        // 4 units at 100.000 leave 156 and arrive on 152: Nợ 152 / Có 156 400.000.
        var transfer = await SavedTransferAsync(books, Day.AddDays(1), second, 4m);
        var preview = await PreviewOfAsync(books, transfer);
        preview.Entries.Single(e => e.IsDebit).AccountNumber.ShouldStartWith("152");
        preview.Entries.Single(e => !e.IsDebit).AccountNumber.ShouldStartWith("156");
        preview.TransferValue.ShouldBe(400_000m);

        await books.PostOkAsync(transfer);
        (await VoucherAsync(books, transfer)).TotalAmount.ShouldBe(400_000m);
        (await books.BalanceAsync("156")).ShouldBe(600_000m);
        (await books.BalanceAsync("152")).ShouldBe(1_000_000m);
        (await StockOfAsync(books, second)).ShouldBe((9m, 1_000_000m));
    }

    [Fact]
    public async Task A_backdated_receipt_reprices_the_transfer_and_the_issue_at_the_target()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = await PostgresFixture.CreateAsync();
        var books = await ReturnBooks.CreateAsync(
            pg, "Công ty tính lại kho", ct, new InitialPolicies(InventoryCosting: InventoryCostingMethod.MovingAverage));
        var second = await books.AddWarehouseAsync("K2", "Kho phụ");
        await books.TradeAsync(VoucherType.PurchaseInvoice, Day, 10m, 100_000m);
        var transfer = await SavedTransferAsync(books, Day.AddDays(2), second, 5m);
        await books.PostOkAsync(transfer);

        // 3 of the 5 units moved at 100.000 each.
        await IssueFromAsync(books, Day.AddDays(3), second, 3m);
        (await books.BalanceAsync("642")).ShouldBe(300_000m);

        // 10 units at 200.000 the day before the transfer: 20 units worth 3.000.000, so 150.000 a unit.
        // The transfer becomes 750.000 and the issue 3 × 150.000 = 450.000.
        await books.TradeAsync(VoucherType.PurchaseInvoice, Day.AddDays(1), 10m, 200_000m);
        (await VoucherAsync(books, transfer)).TotalAmount.ShouldBe(750_000m);
        (await books.BalanceAsync("642")).ShouldBe(450_000m);
        (await StockOfAsync(books, books.Warehouse)).ShouldBe((15m, 2_250_000m));
        (await StockOfAsync(books, second)).ShouldBe((2m, 300_000m));
        (await books.BalanceAsync("156")).ShouldBe(2_550_000m);
    }

    [Fact]
    public async Task The_month_calculation_prices_a_transfer_and_the_issue_at_the_target()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = await PostgresFixture.CreateAsync();
        var books = await ReturnBooks.CreateAsync(
            pg, "Công ty cuối kỳ chuyển kho", ct, new InitialPolicies(InventoryCosting: InventoryCostingMethod.PeriodAverage));
        var second = await books.AddWarehouseAsync("K2", "Kho phụ");
        await books.TradeAsync(VoucherType.PurchaseInvoice, Day, 10m, 100_000m);
        var transfer = await SavedTransferAsync(books, Day.AddDays(1), second, 5m);
        await books.PostOkAsync(transfer);
        await books.TradeAsync(VoucherType.PurchaseInvoice, Day.AddDays(2), 10m, 200_000m);
        await IssueFromAsync(books, Day.AddDays(3), second, 3m);

        // Provisional: 5 units at 100.000 moved, 3 of them issued.
        (await VoucherAsync(books, transfer)).TotalAmount.ShouldBe(500_000m);
        (await books.BalanceAsync("642")).ShouldBe(300_000m);

        // May: the main warehouse has 20 units worth 3.000.000, so 150.000 a unit; the transfer is 750.000 and
        // the issue 3 × 150.000 = 450.000. One transfer and one issue are priced.
        var calculated = await books.RunAsync<CalculateStockCostCommand, Result<StockCostResult>>(new CalculateStockCostCommand(2026, 5));
        calculated.IsSuccess.ShouldBeTrue(calculated.Error?.Message);
        calculated.Value.Issues.ShouldBe(2);
        (await VoucherAsync(books, transfer)).TotalAmount.ShouldBe(750_000m);
        (await books.BalanceAsync("642")).ShouldBe(450_000m);
        (await StockOfAsync(books, books.Warehouse)).ShouldBe((15m, 2_250_000m));
        (await StockOfAsync(books, second)).ShouldBe((2m, 300_000m));
        (await books.BalanceAsync("156")).ShouldBe(2_550_000m);
    }

    /// <summary>A TT200 dataset with one partner, warehouse and item, for the return, allowance and stock voucher tests.</summary>
    private sealed class ReturnBooks
    {
        private PostgresFixture _pg = null!;
        private CancellationToken _ct;
        private Guid _partner;
        private Guid _revenue;
        private Guid _warehouse;
        private Guid _item;

        public DatasetSession Session { get; private set; } = null!;

        public Guid Inventory { get; private set; }

        public Guid Partner => _partner;

        public Guid Warehouse => _warehouse;

        public Guid Item => _item;

        public static async Task<ReturnBooks> CreateAsync(
            PostgresFixture pg, string companyName, CancellationToken ct, InitialPolicies? policies = null)
        {
            await pg.SignInAsAdminAsync();
            var taxCode = "7" + RandomNumberGenerator.GetInt32(100_000_000, 999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var company = await pg.Get<ICommandHandler<CreateCompanyCommand, Result<CompanyOption>>>()
                .HandleAsync(new CreateCompanyCommand(companyName, taxCode, null), ct);
            var created = await pg.Get<ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>>>()
                .HandleAsync(new CreateDatasetCommand(company.Value.Id, "Dữ liệu trả hàng", "TT200", new DateOnly(2026, 1, 1), Policies: policies), ct);
            created.IsSuccess.ShouldBeTrue(created.Error?.Message);
            pg.Track(created.Value.DatabaseName);
            var books = new ReturnBooks
            {
                _pg = pg,
                _ct = ct,
                Session = (await pg.Get<IQueryHandler<OpenDatasetQuery, Result<DatasetSession>>>()
                    .HandleAsync(new OpenDatasetQuery(created.Value.DatasetId, 2026), ct)).Value,
            };

            books._partner = (await books.RunAsync<SavePartnerCommand, Result<SavedPartner>>(new SavePartnerCommand(
                null, null, true, PartnerKind.Organization, new PartnerInfo("Đối tác A"), [new PartnerRoleSettings(PartnerRoleType.Supplier, null), new PartnerRoleSettings(PartnerRoleType.Customer, null)]))).Value.Id;
            books.Inventory = await books.LeafAsync("156");
            books._revenue = await books.LeafAsync("5111");
            books._warehouse = (await books.RunAsync<CreateCatalogItemCommand, Result<CatalogItemDto>>(new CreateCatalogItemCommand("warehouses", "K1", "Kho chính", null))).Value.Id;
            books._item = (await books.RunAsync<SaveItemCommand, Result<ItemDto>>(new SaveItemCommand(null, "H1", "Hàng 1", ItemKind.Goods, null, null, null, null, null))).Value.Id;
            return books;
        }

        public async Task<Guid> AddWarehouseAsync(string code, string name) =>
            (await RunAsync<CreateCatalogItemCommand, Result<CatalogItemDto>>(new CreateCatalogItemCommand("warehouses", code, name, null))).Value.Id;

        public async Task<TResult> RunAsync<TCommand, TResult>(TCommand command)
        {
            await using var scope = _pg.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IDatasetContext>().Open(Session);
            var handler = scope.ServiceProvider.GetService<ICommandHandler<TCommand, TResult>>();
            return handler is not null
                ? await handler.HandleAsync(command, _ct)
                : await scope.ServiceProvider.GetRequiredService<IQueryHandler<TCommand, TResult>>().HandleAsync(command, _ct);
        }

        public Task<Result<PostVoucherOutcome>> PostAsync(Guid id, bool confirm = false) =>
            RunAsync<PostVoucherCommand, Result<PostVoucherOutcome>>(new PostVoucherCommand(id, confirm));

        public async Task PostOkAsync(Guid id)
        {
            var posted = await PostAsync(id, true);
            posted.IsSuccess.ShouldBeTrue(posted.Error?.Message);
        }

        /// <summary>A posted purchase or sales invoice of the item through the warehouse.</summary>
        public async Task<Guid> TradeAsync(VoucherType type, DateOnly date, decimal quantity, decimal price)
        {
            var purchase = type == VoucherType.PurchaseInvoice;
            var saved = await RunAsync<SaveInvoiceCommand, Result<SavedVoucher>>(new SaveInvoiceCommand(
                null, type, null, date, date, date, _partner, "Kho",
                [new InvoiceLineInput(purchase ? Inventory : _revenue, quantity * price, ItemId: _item, Quantity: quantity, UnitPrice: price, WarehouseId: _warehouse)],
                []));
            saved.IsSuccess.ShouldBeTrue(saved.Error?.Message);
            await PostOkAsync(saved.Value.Id);
            return saved.Value.Id;
        }

        public Task<Guid> LineOfAsync(Guid voucherId) => _pg.ScalarAsync<Guid>(
            Session.DatabaseName, $"select id from voucher_line where voucher_id = '{voucherId}' and kind = 'Main'");

        /// <summary>A draft adjustment (a return unless said otherwise) of an invoice, three days after <see cref="Day"/>.</summary>
        public Task<Result<SavedVoucher>> ReturnAsync(
            VoucherType type, Guid original, AdjustmentLineInput line, AdjustmentKind kind = AdjustmentKind.Return) =>
            RunAsync<SaveAdjustmentCommand, Result<SavedVoucher>>(new SaveAdjustmentCommand(
                null, type, null, Day.AddDays(3), Day.AddDays(3), null, original, kind, "Điều chỉnh", [line], []));

        public Task<decimal> BalanceAsync(string prefix) => _pg.ScalarAsync<decimal>(
            Session.DatabaseName,
            $"select coalesce(sum(case when e.side = 'Debit' then e.amount else -e.amount end), 0) from ledger_entry e join account a on a.id = e.account_id where a.number like '{prefix}%'");

        /// <summary>The stock on hand, which the ledger of account 156 must equal.</summary>
        public async Task StockShouldBeAsync(decimal quantity, decimal amount)
        {
            var summary = await RunAsync<StockSummaryQuery, Result<IReadOnlyList<StockSummaryRow>>>(new StockSummaryQuery(Day, Day.AddDays(10)));
            summary.Value.Single().ClosingQuantity.ShouldBe(quantity);
            summary.Value.Single().ClosingAmount.ShouldBe(amount);
            (await BalanceAsync("156")).ShouldBe(amount);
        }

        public Task<Guid> LeafAsync(string prefix) => _pg.ScalarAsync<Guid>(
            Session.DatabaseName,
            $"select a.id from account a where a.number like '{prefix}%' and a.is_active and not exists (select 1 from account c where c.parent_id = a.id) order by a.number limit 1");
    }
}
