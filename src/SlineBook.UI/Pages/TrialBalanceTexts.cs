using System.Net;
using System.Text;
using SlineBook.Application.Reports;
using SlineBook.UI.Components;

namespace SlineBook.UI;

/// <summary>Texts of the trial balance screen.</summary>
public static class TrialBalancePageTexts
{
    public const string Title = "Bảng cân đối số phát sinh";
    public const string Subtitle = "Số dư và phát sinh theo tài khoản. Bấm vào tài khoản chi tiết để mở sổ.";
    public const string From = "Từ ngày";
    public const string To = "Đến ngày";
    public const string Level = "Cấp tài khoản";
    public const string AllLevels = "Tất cả";
    public const string TwoSided = "Hiển thị số dư 2 bên";
    public const string Number = "Số hiệu TK";
    public const string Name = "Tên tài khoản";
    public const string Opening = "Số dư đầu kỳ";
    public const string Period = "Phát sinh trong kỳ";
    public const string Closing = "Số dư cuối kỳ";
    public const string Debit = "Nợ";
    public const string Credit = "Có";
    public const string Total = "Tổng cộng";
    public const string Unbalanced = "Tổng Nợ và tổng Có không bằng nhau.";
    public const string Empty = "Không có số liệu trong kỳ.";
}

/// <summary>Printable page of the trial balance, as shown on screen.</summary>
public static class TrialBalanceDocument
{
    public static string Build(string companyName, string? taxCode, DateOnly from, DateOnly to, IReadOnlyList<TrialBalanceRow> rows, TrialBalanceRow total)
    {
        var html = new StringBuilder();
        html.Append("<!DOCTYPE html><html lang=\"vi\"><head><meta charset=\"utf-8\"><style>")
            .Append("@page{size:A4 landscape;margin:12mm}body{font:12px 'Times New Roman',serif;color:#000}")
            .Append("h2{text-align:center;margin:8px 0 2px}p.c{text-align:center;margin:0 0 8px}")
            .Append("table{width:100%;border-collapse:collapse}th,td{border:1px solid #000;padding:2px 4px}")
            .Append("td.n{text-align:right;white-space:nowrap}tr.b{font-weight:bold}thead{display:table-header-group}")
            .Append("</style></head><body>")
            .Append("<div><b>").Append(Encode(companyName)).Append("</b></div>");
        if (!string.IsNullOrWhiteSpace(taxCode))
        {
            html.Append("<div>MST: ").Append(Encode(taxCode)).Append("</div>");
        }

        html.Append("<h2>").Append(Encode(TrialBalancePageTexts.Title.ToUpperInvariant())).Append("</h2>")
            .Append("<p class=\"c\">Từ ngày ").Append(SbFormat.Date(from)).Append(" đến ngày ").Append(SbFormat.Date(to)).Append("</p>")
            .Append("<table><thead><tr><th rowspan=\"2\">").Append(TrialBalancePageTexts.Number)
            .Append("</th><th rowspan=\"2\">").Append(TrialBalancePageTexts.Name)
            .Append("</th><th colspan=\"2\">").Append(TrialBalancePageTexts.Opening)
            .Append("</th><th colspan=\"2\">").Append(TrialBalancePageTexts.Period)
            .Append("</th><th colspan=\"2\">").Append(TrialBalancePageTexts.Closing).Append("</th></tr><tr>");
        for (var i = 0; i < 3; i++)
        {
            html.Append("<th>").Append(TrialBalancePageTexts.Debit).Append("</th><th>").Append(TrialBalancePageTexts.Credit).Append("</th>");
        }

        html.Append("</tr></thead><tbody>");
        foreach (var row in rows)
        {
            Row(row, row.Number, row.Name, row.Level == 1);
        }

        Row(total, string.Empty, TrialBalancePageTexts.Total, true);
        return html.Append("</tbody></table></body></html>").ToString();

        void Row(TrialBalanceRow row, string number, string name, bool bold)
        {
            html.Append(bold ? "<tr class=\"b\">" : "<tr>")
                .Append("<td>").Append(Encode(number)).Append("</td><td>").Append(Encode(name)).Append("</td>");
            foreach (var value in new[] { row.OpeningDebit, row.OpeningCredit, row.PeriodDebit, row.PeriodCredit, row.ClosingDebit, row.ClosingCredit })
            {
                html.Append("<td class=\"n\">").Append(value == 0m ? string.Empty : SbFormat.Number(value, 0)).Append("</td>");
            }

            html.Append("</tr>");
        }
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
