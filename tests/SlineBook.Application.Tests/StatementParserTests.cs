using SlineBook.Application.Banking.Statements;

namespace SlineBook.Application.Tests;

/// <summary>Statements made up here in the shape of the built-in layouts; no real bank data.</summary>
public class StatementParserTests
{
    private static SheetGrid Grid(string sheet, params object?[][] rows) =>
        new(sheet, rows.Select((cells, r) => new SheetRow(r + 1, cells
            .Select((value, c) => (value, Column: c + 1))
            .Where(x => x.value is not null)
            .ToDictionary(x => x.Column, x => x.value is int n ? new SheetCell(n.ToString(System.Globalization.CultureInfo.InvariantCulture), n) : new SheetCell((string)x.value!)))).ToList());

    private static SheetGrid Vcb(string closing = "1,350,000 VND") => Grid(
        "Vietcombank_Account_Statement",
        ["Số tài khoản/ Account number:", null, "0123456789"],
        ["Mã số thuế/Đăng ký kinh doanh:", null, "0100000000"],
        ["Từ/ From:", null, "01/12/2026", null, "Đến/ To:", "02/12/2026"],
        ["Số dư đầu kỳ/ Opening balance:", null, "1,000,000 VND"],
        ["STT\nNo.", "Ngày1/\nTNX Date/ Số CT/ Doc No", "Ngày hiệu lực2/\nEffective date", "Số tiền ghi nợ/\nDebit", "Số tiền ghi có/\nCredit", "Số dư/\nBalance", "Nội dung chi tiết/\nTransactions in detail"],
        ["1", "01/12/2026 / 5078 - 1", "01/12/2026", null, "500,000", "1,500,000", "Khach tra tien"],
        ["2", "02/12/2026 / 5078 - 2", "02/12/2026", "150,000", null, "1,350,000", "Tra tien dien"],
        ["Tổng số/ Total:", null, "500,000 VND"],
        ["Số dư cuối kỳ/ Closing balance:", null, closing]);

    private static SheetGrid Techcombank() => Grid(
        "Txn enquiry",
        ["NGÂN HÀNG TMCP KỸ THƯƠNG VIỆT NAM"],
        ["MST/Tax code: 0100230800"],
        ["Số tài khoản/Account number", "19000000", null, "Số dư đầu ngày/Opening balance", null, null, 1_000_000],
        ["Ngày KH thực hiện/Requesting date", "Ngày giao dịch/Transaction date", "Số bút toán/Reference number", "Tài khoản đối ứng / Remitter's account number", "Tên tài khoản đối ứng/Remitter's account name", "Diễn giải/Description", "Nợ/Debit", "Có/Credit", "Phí/Lãi\nFee/Interest", "Thuế/Transaction VAT", "Số dư/Running balance"],
        ["2026-12-02 08:00:00", "2026-12-02", "FT2", "VND150", null, "Mua hang bang the", -200_000, null, -2_000, -200, 1_097_800],
        ["2026-12-01 09:30:00", "2026-12-01", "FT1", "112233", "CONG TY A", "Cong ty A tra tien", null, 300_000, null, null, 1_300_000],
        [null, "Phiếu này được in từ hệ thống"]);

    private static ParsedStatement Read(SheetGrid grid)
    {
        var layout = StatementParser.Detect(grid, BuiltInStatementLayouts.All).ShouldNotBeNull();
        return StatementParser.Parse(grid, layout).ShouldNotBeNull();
    }

    [Fact]
    public void Vietcombank_is_recognised_and_read()
    {
        var statement = Read(Vcb());

        statement.Layout.Code.ShouldBe("vcb");
        statement.AccountNumber.ShouldBe("0123456789");
        statement.TaxCode.ShouldBe("0100000000");
        statement.PeriodFrom.ShouldBe(new DateOnly(2026, 12, 1));
        statement.PeriodTo.ShouldBe(new DateOnly(2026, 12, 2));
        statement.OpeningBalance.ShouldBe(1_000_000m);
        statement.ClosingBalance.ShouldBe(1_350_000m);
        statement.Errors.ShouldBeEmpty();
        statement.Lines.Count.ShouldBe(2);
        statement.Lines[0].Reference.ShouldBe("5078 - 1");
        statement.Lines[0].MoneyIn.ShouldBe(500_000m);
        statement.Lines[1].MoneyOut.ShouldBe(150_000m);
    }

    [Fact]
    public void A_newest_first_statement_is_turned_round_and_fee_and_vat_are_kept_apart()
    {
        var statement = Read(Techcombank());

        statement.Layout.Code.ShouldBe("tcb");
        statement.TaxCode.ShouldBeNull();
        statement.Errors.ShouldBeEmpty();
        statement.Lines.Select(l => l.Reference).ShouldBe(["FT1", "FT2"]);
        statement.Lines[0].CounterName.ShouldBe("CONG TY A");
        var card = statement.Lines[1];
        card.MoneyOut.ShouldBe(200_000m);
        card.Fee.ShouldBe(2_000m);
        card.FeeVat.ShouldBe(200m);
        statement.ClosingBalance.ShouldBe(1_097_800m);
    }

    [Fact]
    public void A_balance_that_does_not_add_up_is_an_error()
    {
        var statement = Read(Vcb(closing: "9,999,999 VND"));

        statement.Errors.ShouldContain(StatementTexts.ClosingMismatch);
    }

    [Fact]
    public void A_user_layout_needs_every_title()
    {
        var grid = Grid("Sheet1", ["Ngày GD", "Rút ra", "Diễn tả"], ["01/12/2026", "1.000", "x"]);
        var columns = new Dictionary<StatementField, string>
        {
            [StatementField.TransactionTime] = "Ngày GD",
            [StatementField.Debit] = "Rút ra",
            [StatementField.Description] = "Diễn tả",
        };
        var layout = new StatementLayout("custom:1", "Ví dụ", columns, [], ExactTitles: true);

        StatementParser.Detect(grid, [layout]).ShouldBe(layout);
        columns[StatementField.Balance] = "Còn lại";
        StatementParser.Detect(grid, [layout]).ShouldBeNull();
    }

    [Theory]
    [InlineData("1,234,567", 1234567)]
    [InlineData("1.234.567", 1234567)]
    [InlineData("16,271,462 VND", 16271462)]
    [InlineData("815", 815)]
    [InlineData("", 0)]
    public void Amounts_written_as_text(string text, int expected) =>
        StatementParser.ParseAmount(text).ShouldBe(expected);

    [Fact]
    public void The_same_transaction_has_the_same_fingerprint_whatever_the_wrapping()
    {
        var account = Guid.NewGuid();
        var first = new ParsedLine(1, new(2026, 12, 1), new(2026, 12, 1), null, "FT1", 0m, 20_000m, 0m, 0m, 80_000m, null, null, null, "chuyen tien phi");
        var wrapped = first with { Row = 9, Description = "chuyen tien p hi" };
        var vat = first with { MoneyOut = 2_000m, Balance = 78_000m };

        var prints = StatementReading.Fingerprints(account, [first, wrapped, vat]).Select(x => x.Fingerprint).ToList();

        // The second is the same text seen twice in one file, so it is counted as a second transaction.
        prints.Distinct().Count().ShouldBe(3);
        StatementReading.Fingerprints(account, [wrapped]).Single().Fingerprint.ShouldBe(prints[0]);
    }
}
