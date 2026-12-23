using SlineBook.Domain.Common;
using SlineBook.Domain.Vouchers;

namespace SlineBook.Domain.Tests;

public class VoucherTests
{
    private static readonly Guid A = Guid.CreateVersion7();
    private static readonly Guid B = Guid.CreateVersion7();
    private static readonly Guid C = Guid.CreateVersion7();
    private static readonly DateOnly Day = new(2026, 12, 6);

    private static VoucherHeader Header(
        PaymentMethod method = PaymentMethod.None,
        decimal paid = 0m,
        Guid? bank = null) =>
        new(Day, Day, PaymentMethod: method, PaymentAmount: paid, BankAccountId: bank);

    private static Voucher Invoice(VoucherHeader? header = null) =>
        Voucher.Create(VoucherType.PurchaseInvoice, "MH00001", header ?? Header());

    [Fact]
    public void Total_sums_main_and_tax_lines_but_not_cost_lines()
    {
        var voucher = Invoice();
        voucher.ReplaceLines(
        [
            new VoucherLineInput(A, B, 10_000_000m),
            new VoucherLineInput(C, B, 1_000_000m, Kind: VoucherLineKind.Tax),
            new VoucherLineInput(A, C, 7_000_000m, Kind: VoucherLineKind.Cost),
        ]);

        voucher.TotalAmount.ShouldBe(11_000_000m);
        voucher.Lines.Select(l => l.LineNo).ShouldBe([1, 2, 3]);
    }

    [Fact]
    public void Only_a_stock_issue_has_lines_without_an_amount_and_it_has_no_other_entered_lines()
    {
        var issue = Voucher.Create(VoucherType.StockIssue, "PXK00001", Header());
        issue.ReplaceLines([new VoucherLineInput(A, B, 0m, Kind: VoucherLineKind.StockIssue, Quantity: 2m)]);
        issue.TotalAmount.ShouldBe(0m);
        LedgerEntry.FromLine(issue, issue.Lines[0]).ShouldBeEmpty();

        Should.Throw<DomainException>(() => issue.ReplaceLines([new VoucherLineInput(A, B, 1m, Kind: VoucherLineKind.StockIssue)]))
            .Code.ShouldBe("voucher.line_amount_invalid");
        Should.Throw<DomainException>(() => issue.ReplaceLines([new VoucherLineInput(A, B, 1m)]))
            .Code.ShouldBe("voucher.line_kind_invalid");
        Should.Throw<DomainException>(() => Invoice().ReplaceLines([new VoucherLineInput(A, B, 0m, Kind: VoucherLineKind.StockIssue)]))
            .Code.ShouldBe("voucher.line_kind_invalid");
        Should.Throw<DomainException>(() => Voucher.Create(VoucherType.StockReceipt, "PNK00001", Header())
                .ReplaceLines([new VoucherLineInput(A, B, 0m)]))
            .Code.ShouldBe("voucher.line_amount_invalid");
    }

    [Fact]
    public void The_total_of_a_stock_issue_is_its_cost_while_it_is_posted()
    {
        var issue = Voucher.Create(VoucherType.StockIssue, "PXK00001", Header());
        issue.ReplaceLines([new VoucherLineInput(A, B, 0m, Kind: VoucherLineKind.StockIssue, Quantity: 2m)]);
        Should.Throw<DomainException>(() => issue.SetStockCost(1m)).Code.ShouldBe("voucher.stock_cost_invalid");

        issue.Post(DateTimeOffset.UtcNow, "admin");
        issue.SetStockCost(600_000m);
        issue.TotalAmount.ShouldBe(600_000m);

        issue.Unpost();
        issue.TotalAmount.ShouldBe(0m);

        var receipt = Voucher.Create(VoucherType.StockReceipt, "PNK00001", Header());
        receipt.ReplaceLines([new VoucherLineInput(A, B, 5m)]);
        receipt.Post(DateTimeOffset.UtcNow, "admin");
        Should.Throw<DomainException>(() => receipt.SetStockCost(1m)).Code.ShouldBe("voucher.stock_cost_invalid");
    }

    [Fact]
    public void Only_a_transfer_has_transfer_lines_and_only_they_may_keep_one_account_on_both_sides()
    {
        var from = Guid.NewGuid();
        var to = Guid.NewGuid();
        var line = new VoucherLineInput(A, A, 0m, Kind: VoucherLineKind.StockTransfer, Quantity: 2m, WarehouseId: from, ToWarehouseId: to);
        var transfer = Voucher.Create(VoucherType.StockTransfer, "PCK00001", Header());
        transfer.ReplaceLines([line]);
        transfer.TotalAmount.ShouldBe(0m);
        LedgerEntry.FromLine(transfer, transfer.Lines[0]).ShouldBeEmpty();

        Should.Throw<DomainException>(() => transfer.ReplaceLines([line with { Amount = 1m }])).Code.ShouldBe("voucher.line_amount_invalid");
        Should.Throw<DomainException>(() => transfer.ReplaceLines([line with { ToWarehouseId = from }])).Code.ShouldBe("voucher.line_warehouse_invalid");
        Should.Throw<DomainException>(() => transfer.ReplaceLines([line with { ToWarehouseId = null }])).Code.ShouldBe("voucher.line_warehouse_invalid");
        Should.Throw<DomainException>(() => transfer.ReplaceLines([line with { WarehouseId = null }])).Code.ShouldBe("voucher.line_warehouse_invalid");
        Should.Throw<DomainException>(() => transfer.ReplaceLines([new VoucherLineInput(A, B, 1m)])).Code.ShouldBe("voucher.line_kind_invalid");
        Should.Throw<DomainException>(() => Invoice().ReplaceLines([line])).Code.ShouldBe("voucher.line_kind_invalid");
        Should.Throw<DomainException>(() => Invoice().ReplaceLines([new VoucherLineInput(A, B, 1m, WarehouseId: from, ToWarehouseId: to)]))
            .Code.ShouldBe("voucher.line_warehouse_invalid");
        Should.Throw<DomainException>(() => Invoice().ReplaceLines([new VoucherLineInput(A, A, 1m)])).Code.ShouldBe("voucher.line_same_account");

        transfer.Post(DateTimeOffset.UtcNow, "admin");
        transfer.SetStockCost(400_000m);
        transfer.TotalAmount.ShouldBe(400_000m);
        transfer.Unpost();
        transfer.TotalAmount.ShouldBe(0m);
    }

    [Fact]
    public void A_due_date_belongs_to_invoices_and_is_not_before_the_invoice_date()
    {
        var invoiced = Day.AddDays(-5);
        Invoice(Header() with { InvoiceDate = invoiced, DueDate = invoiced }).DueDate.ShouldBe(invoiced);
        Invoice().DueDate.ShouldBeNull();
        Should.Throw<DomainException>(() => Invoice(Header() with { InvoiceDate = invoiced, DueDate = invoiced.AddDays(-1) }))
            .Code.ShouldBe("voucher.due_date_invalid");

        // Without an invoice date the posting date is the limit.
        Should.Throw<DomainException>(() => Invoice(Header() with { DueDate = Day.AddDays(-1) })).Code.ShouldBe("voucher.due_date_invalid");

        // Other vouchers do not keep one, whatever it says.
        Voucher.Create(VoucherType.CashReceipt, "PT00001", Header() with { DueDate = Day.AddDays(-1) }).DueDate.ShouldBeNull();
    }

    [Fact]
    public void A_line_needs_two_different_accounts_and_a_positive_amount()
    {
        var voucher = Invoice();

        Should.Throw<DomainException>(() => voucher.ReplaceLines([new VoucherLineInput(A, A, 1m)])).Code.ShouldBe("voucher.line_same_account");
        Should.Throw<DomainException>(() => voucher.ReplaceLines([new VoucherLineInput(A, B, 0m)])).Code.ShouldBe("voucher.line_amount_invalid");
        Should.Throw<DomainException>(() => voucher.ReplaceLines([new VoucherLineInput(Guid.Empty, B, 1m)])).Code.ShouldBe("voucher.line_account_required");
    }

    [Fact]
    public void A_posted_voucher_cannot_be_edited_until_it_is_unposted()
    {
        var voucher = Invoice();
        voucher.ReplaceLines([new VoucherLineInput(A, B, 100m)]);
        voucher.Post(DateTimeOffset.UtcNow, "ha");

        voucher.Status.ShouldBe(VoucherStatus.Posted);
        Should.Throw<DomainException>(() => voucher.Update(Header())).Code.ShouldBe("voucher.not_editable");
        Should.Throw<DomainException>(() => voucher.ReplaceLines([new VoucherLineInput(A, B, 1m)])).Code.ShouldBe("voucher.not_editable");
        Should.Throw<DomainException>(() => voucher.Post(DateTimeOffset.UtcNow, null)).Code.ShouldBe("voucher.already_posted");

        voucher.Unpost();
        voucher.Status.ShouldBe(VoucherStatus.Draft);
        voucher.PostedAt.ShouldBeNull();
        voucher.Update(Header());
    }

    [Fact]
    public void A_voucher_without_lines_cannot_be_posted()
    {
        Should.Throw<DomainException>(() => Invoice().Post(DateTimeOffset.UtcNow, null)).Code.ShouldBe("voucher.no_lines");
    }

    [Fact]
    public void Immediate_payment_rules()
    {
        Should.Throw<DomainException>(() => Voucher.Create(VoucherType.CashReceipt, "PT00001", Header(PaymentMethod.Cash, 1m)))
            .Code.ShouldBe("voucher.payment_not_supported");
        Should.Throw<DomainException>(() => Invoice(Header(PaymentMethod.Bank, 1m))).Code.ShouldBe("voucher.payment_bank_required");
        Should.Throw<DomainException>(() => Invoice(Header(PaymentMethod.Cash, 1m, Guid.CreateVersion7()))).Code.ShouldBe("voucher.payment_bank_unexpected");
        Should.Throw<DomainException>(() => Invoice(Header(PaymentMethod.Cash, 0m))).Code.ShouldBe("voucher.payment_amount_invalid");
        Should.Throw<DomainException>(() => Invoice(Header(paid: 5m))).Code.ShouldBe("voucher.payment_not_chosen");
        Should.Throw<DomainException>(() => Invoice(Header(bank: Guid.CreateVersion7()))).Code.ShouldBe("voucher.bank_unexpected");

        var voucher = Invoice(Header(PaymentMethod.Cash, 11_000_000m));
        Should.Throw<DomainException>(() => voucher.ReplaceLines([new VoucherLineInput(A, B, 10_000_000m)]))
            .Code.ShouldBe("voucher.payment_exceeds_total");
        voucher.ReplaceLines([new VoucherLineInput(A, B, 10_000_000m), new VoucherLineInput(C, B, 1_000_000m, Kind: VoucherLineKind.Tax)]);
        voucher.TotalAmount.ShouldBe(11_000_000m);
    }

    [Fact]
    public void Bank_vouchers_need_a_bank_account()
    {
        Should.Throw<DomainException>(() => Voucher.Create(VoucherType.BankDebit, "BN00001", Header())).Code.ShouldBe("voucher.bank_required");
        var voucher = Voucher.Create(VoucherType.BankCredit, "BC00001", Header(bank: Guid.CreateVersion7()));
        voucher.BankAccountId.ShouldNotBeNull();
    }

    [Fact]
    public void Only_base_currency_is_accepted_for_now()
    {
        Should.Throw<DomainException>(() => Invoice(Header() with { CurrencyCode = "USD", ExchangeRate = 25_000m }))
            .Code.ShouldBe("voucher.currency_unsupported");
    }

    [Fact]
    public void Number_is_required_without_spaces_and_feeds_the_search_text()
    {
        Should.Throw<DomainException>(() => Voucher.Create(VoucherType.CashPayment, " ", Header())).Code.ShouldBe("voucher.number_invalid");
        Should.Throw<DomainException>(() => Voucher.Create(VoucherType.CashPayment, "PC 1", Header())).Code.ShouldBe("voucher.number_invalid");

        var voucher = Voucher.Create(VoucherType.CashPayment, "PC00125", Header() with { Description = "Tạm ứng nhân viên", PartnerSearchText = "NV01 Đào Thanh Hà" });
        voucher.SearchText.ShouldContain("pc00125");
        voucher.SearchText.ShouldContain("tam ung nhan vien");
        voucher.SearchText.ShouldContain("dao thanh ha");
    }

    [Fact]
    public void Auto_generated_voucher_points_to_its_invoice()
    {
        var payment = Voucher.Create(VoucherType.CashPayment, "PC00001", Header());
        var invoiceId = Guid.CreateVersion7();
        payment.MarkAutoGenerated(invoiceId);

        payment.IsAutoGenerated.ShouldBeTrue();
        payment.ParentVoucherId.ShouldBe(invoiceId);
        Should.Throw<DomainException>(() => payment.MarkAutoGenerated(Guid.Empty));
    }

    [Fact]
    public void Payment_voucher_type_follows_the_invoice_and_the_method()
    {
        VoucherTypeInfo.PaymentVoucherType(VoucherType.PurchaseInvoice, PaymentMethod.Cash).ShouldBe(VoucherType.CashPayment);
        VoucherTypeInfo.PaymentVoucherType(VoucherType.PurchaseInvoice, PaymentMethod.Bank).ShouldBe(VoucherType.BankDebit);
        VoucherTypeInfo.PaymentVoucherType(VoucherType.SalesInvoice, PaymentMethod.Cash).ShouldBe(VoucherType.CashReceipt);
        VoucherTypeInfo.PaymentVoucherType(VoucherType.SalesInvoice, PaymentMethod.Bank).ShouldBe(VoucherType.BankCredit);
        Should.Throw<ArgumentException>(() => VoucherTypeInfo.PaymentVoucherType(VoucherType.SalesInvoice, PaymentMethod.None));
    }

    [Fact]
    public void Every_voucher_type_has_a_distinct_prefix()
    {
        var prefixes = Enum.GetValues<VoucherType>().Select(VoucherTypeInfo.DefaultPrefix).ToList();
        prefixes.Distinct().Count().ShouldBe(prefixes.Count);
    }
}

public class MoneyRoundingTests
{
    [Theory]
    [InlineData(2.5, 0, 3)]
    [InlineData(-2.5, 0, -3)]
    [InlineData(2.4, 0, 2)]
    [InlineData(1.005, 2, 1.01)]
    public void Midpoints_round_away_from_zero(double value, int decimals, double expected) =>
        MoneyRounding.Round((decimal)value, decimals).ShouldBe((decimal)expected);

    [Fact]
    public void Percent_of_uses_the_entered_rate()
    {
        MoneyRounding.PercentOf(1_000_005m, 10m, 0).ShouldBe(100_001m);
        MoneyRounding.PercentOf(100m, 2.5m, 2).ShouldBe(2.5m);
    }

    [Fact]
    public void Allocation_always_adds_up_to_the_total()
    {
        var parts = MoneyRounding.Allocate(100m, [1m, 1m, 1m], 0);
        parts.Sum().ShouldBe(100m);
        parts.ShouldBe([34m, 33m, 33m]);
        MoneyRounding.Allocate(10m, [3m, 7m], 0).ShouldBe([3m, 7m]);
    }

    [Fact]
    public void Allocation_rejects_bad_weights()
    {
        Should.Throw<DomainException>(() => MoneyRounding.Allocate(10m, [], 0));
        Should.Throw<DomainException>(() => MoneyRounding.Allocate(10m, [0m, 0m], 0));
        Should.Throw<DomainException>(() => MoneyRounding.Allocate(10m, [-1m, 2m], 0));
    }
}
