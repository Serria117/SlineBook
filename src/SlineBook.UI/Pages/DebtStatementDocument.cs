using System.Globalization;
using System.Text;
using SlineBook.Application.Reports;
using SlineBook.Domain.Common;
using SlineBook.UI.Components;

namespace SlineBook.UI.Pages;

/// <summary>
/// The printable biên bản đối chiếu công nợ as a self-contained A4 page. The layout was designed for SlineBook
/// (no legally prescribed form); representatives are left blank to be filled in by hand.
/// </summary>
internal static class DebtStatementDocument
{
    private const string Blank = "........................................";

    private const string Style = """
        @page { size: A4; margin: 15mm 15mm 15mm 20mm; }
        body { font-family: "Times New Roman", serif; font-size: 13pt; line-height: 1.35; color: #000; margin: 0; background: #fff; }
        .page { padding: 8mm; }
        @media print { .page { padding: 0; } }
        .c { text-align: center; } .r { text-align: right; white-space: nowrap; }
        .motto { text-align: center; font-weight: 700; }
        .motto span { display: inline-block; border-bottom: 1px solid #000; }
        h1 { font-size: 16pt; margin: 18px 0 2px; text-align: center; }
        p { margin: 5px 0; }
        table { width: 100%; border-collapse: collapse; font-size: 11.5pt; margin: 8px 0; }
        th, td { border: 1px solid #000; padding: 3px 5px; vertical-align: top; }
        tr { break-inside: avoid; }
        .sign { display: flex; text-align: center; margin-top: 18px; break-inside: avoid; }
        .sign div { flex: 1; height: 38mm; }
        """;

    public static string Build(DebtStatement s)
    {
        var receivable = s.Side == DebtSide.Receivable;
        var html = new StringBuilder();
        html.Append("<!doctype html><html lang=\"vi\"><head><meta charset=\"utf-8\"><title>Biên bản đối chiếu công nợ</title><style>")
            .Append(Style)
            .Append("</style></head><body><div class=\"page\">")
            .Append("<div class=\"motto\">CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM<br><span>Độc lập – Tự do – Hạnh phúc</span></div>")
            .Append("<h1>BIÊN BẢN ĐỐI CHIẾU CÔNG NỢ</h1>")
            .Append(CultureInfo.InvariantCulture, $"<p class=\"c\"><i>Số: ........ · Kỳ đối chiếu: từ ngày {SbFormat.Date(s.From)} đến ngày {SbFormat.Date(s.To)}</i></p>")
            .Append("<p>Hôm nay, ngày ..... tháng ..... năm ........, tại ........................................................., chúng tôi gồm:</p>");

        AppendParty(html, "BÊN A", receivable ? "bên bán" : "bên mua", s.Company);
        AppendParty(html, "BÊN B", receivable ? "bên mua" : "bên bán", s.Partner);

        var account = receivable ? "phải thu của khách hàng (tài khoản 131)" : "phải trả cho người bán (tài khoản 331)";
        html.Append(CultureInfo.InvariantCulture, $"<p>Hai bên cùng đối chiếu công nợ <b>{account}</b>, đơn vị tính: đồng Việt Nam.</p>")
            .Append("<table><thead><tr><th>Ngày</th><th>Chứng từ</th><th>Số hóa đơn</th><th>Diễn giải</th>")
            .Append("<th>Phát sinh tăng</th><th>Phát sinh giảm</th><th>Số dư</th></tr></thead><tbody>")
            .Append(CultureInfo.InvariantCulture, $"<tr><td colspan=\"6\"><b>1. Số dư đầu kỳ</b></td><td class=\"r\"><b>{Money(s.Opening)}</b></td></tr>");

        foreach (var line in s.Lines)
        {
            var description = string.IsNullOrWhiteSpace(line.Description) ? VoucherPageTexts.TypeName(line.VoucherType) : line.Description;
            html.Append(CultureInfo.InvariantCulture, $"<tr><td>{SbFormat.Date(line.PostingDate)}</td><td>{Text(line.VoucherNumber)}</td><td>{Text(line.InvoiceNumbers)}</td>")
                .Append(CultureInfo.InvariantCulture, $"<td>{Text(description)}</td><td class=\"r\">{Movement(line.Increase)}</td><td class=\"r\">{Movement(line.Decrease)}</td>")
                .Append(CultureInfo.InvariantCulture, $"<td class=\"r\">{Money(line.Balance)}</td></tr>");
        }

        html.Append(CultureInfo.InvariantCulture, $"<tr><td colspan=\"4\"><b>2. Cộng phát sinh trong kỳ</b></td><td class=\"r\"><b>{Money(s.Increase)}</b></td>")
            .Append(CultureInfo.InvariantCulture, $"<td class=\"r\"><b>{Money(s.Decrease)}</b></td><td></td></tr>")
            .Append(CultureInfo.InvariantCulture, $"<tr><td colspan=\"6\"><b>3. Số dư cuối kỳ</b></td><td class=\"r\"><b>{Money(s.Closing)}</b></td></tr></tbody></table>");

        // A negative balance is an advance, so the debt runs the other way. Bên B owes when a customer owes us.
        var amount = Math.Abs(s.Closing);
        var partnerOwes = receivable == (s.Closing > 0m);
        var conclusion = amount == 0m
            ? "hai bên không còn công nợ phải thanh toán"
            : $"<b>{(partnerOwes ? "Bên B còn phải trả Bên A" : "Bên A còn phải trả Bên B")} số tiền: {Money(amount)} đồng</b>";
        html.Append(CultureInfo.InvariantCulture, $"<p><b>Kết luận:</b> Tính đến hết ngày {SbFormat.Date(s.To)}, {conclusion}.</p>");
        if (amount != 0m)
        {
            html.Append(CultureInfo.InvariantCulture, $"<p><i>Bằng chữ: {VietnameseNumberWords.Read(amount)} đồng.</i></p>");
        }

        html.Append("<p>Ý kiến khác (nếu có): ..............................................................................................................</p>")
            .Append("<p>.........................................................................................................................................................</p>")
            .Append("<p>Biên bản được lập thành 02 bản có giá trị như nhau, mỗi bên giữ 01 bản.</p>")
            .Append("<div class=\"sign\"><div><b>ĐẠI DIỆN BÊN A</b><br><i>(Ký, ghi rõ họ tên, đóng dấu)</i></div>")
            .Append("<div><b>ĐẠI DIỆN BÊN B</b><br><i>(Ký, ghi rõ họ tên, đóng dấu)</i></div></div>")
            .Append("</div></body></html>");
        return html.ToString();
    }

    private static void AppendParty(StringBuilder html, string side, string role, DebtParty party) =>
        html.Append(CultureInfo.InvariantCulture, $"<p><b>{side} ({role}): {Text(party.Name.ToUpper(CultureInfo.GetCultureInfo("vi-VN")))}</b></p>")
            .Append(CultureInfo.InvariantCulture, $"<p>Địa chỉ: {Text(Or(party.Address))}</p>")
            .Append(CultureInfo.InvariantCulture, $"<p>Mã số thuế: {Text(Or(party.TaxCode))}</p>")
            .Append(CultureInfo.InvariantCulture, $"<p>Đại diện: {Blank} &nbsp; Chức vụ: {Blank}</p>");

    private static string Or(string? value) => string.IsNullOrWhiteSpace(value) ? Blank : value;

    // Encodes markup characters only; Vietnamese letters stay as they are.
    private static string Text(string? value) => (value ?? string.Empty).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    private static string Money(decimal value) => SbFormat.Number(value, 0);

    private static string Movement(decimal value) => value == 0m ? string.Empty : Money(value);
}
