using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml.Linq;
using ClosedXML.Excel;
using SlineBook.Application.EInvoices;

namespace SlineBook.Infrastructure.Tests;

/// <summary>Made-up e-invoices for tests; no real company or invoice data.</summary>
internal static class EInvoiceSamples
{
    public sealed record Line(string Name, decimal Amount, string Rate = "8%", int Nature = 1, string Unit = "Gói", string? Code = null);

    public sealed record Related(int Kind, string Series, string InvoiceNo);

    public sealed record Invoice(
        string No,
        string SellerTaxCode,
        string BuyerTaxCode,
        IReadOnlyList<Line> Lines,
        string Date = "2026-05-10",
        string Series = "C26TAA",
        Related? Relation = null,
        string SellerName = "Công ty Bán Thử",
        string BuyerName = "Công ty Mua Thử");

    private static string N(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    private static decimal Percent(string rate) =>
        rate.EndsWith('%') ? decimal.Parse(rate.TrimEnd('%'), CultureInfo.InvariantCulture) : 0m;

    public static EInvoiceSourceFile Xml(Invoice invoice)
    {
        var groups = invoice.Lines.Where(l => l.Nature != 4)
            .GroupBy(l => l.Rate)
            .Select(g => (Rate: g.Key, Goods: g.Sum(l => l.Nature == 3 ? -l.Amount : l.Amount)))
            .Select(g => (g.Rate, g.Goods, Tax: Math.Round(g.Goods * Percent(g.Rate) / 100m, 0, MidpointRounding.AwayFromZero)))
            .ToList();
        var goods = groups.Sum(g => g.Goods);
        var tax = groups.Sum(g => g.Tax);

        var general = new XElement(
            "TTChung",
            new XElement("PBan", "2.0.0"),
            new XElement("KHMSHDon", "1"),
            new XElement("KHHDon", invoice.Series),
            new XElement("SHDon", invoice.No),
            new XElement("NLap", invoice.Date),
            new XElement("DVTTe", "VND"),
            new XElement("TGia", "1"),
            // Ordinary invoices of some issuers carry an empty block.
            invoice.Relation is { } r
                ? new XElement("TTHDLQuan", new XElement("TCHDon", r.Kind), new XElement("KHHDCLQuan", r.Series), new XElement("SHDCLQuan", r.InvoiceNo))
                : new XElement("TTHDLQuan"));

        var body = new XElement(
            "NDHDon",
            new XElement("NBan", new XElement("Ten", invoice.SellerName), new XElement("MST", invoice.SellerTaxCode), new XElement("DChi", "Địa chỉ người bán")),
            new XElement("NMua", new XElement("Ten", invoice.BuyerName), new XElement("MST", invoice.BuyerTaxCode)),
            new XElement(
                "DSHHDVu",
                invoice.Lines.Select((l, i) => new XElement(
                    "HHDVu",
                    new XElement("TChat", l.Nature),
                    new XElement("STT", i + 1),
                    l.Code is null ? null : new XElement("MHHDVu", l.Code),
                    new XElement("THHDVu", l.Name),
                    new XElement("DVTinh", l.Unit),
                    new XElement("SLuong", "1"),
                    new XElement("DGia", N(l.Amount)),
                    new XElement("ThTien", N(l.Amount)),
                    new XElement("TSuat", l.Rate)))),
            new XElement(
                "TToan",
                new XElement(
                    "THTTLTSuat",
                    groups.Select(g => new XElement("LTSuat", new XElement("TSuat", g.Rate), new XElement("ThTien", N(g.Goods)), new XElement("TThue", N(g.Tax))))),
                new XElement("TgTCThue", N(goods)),
                new XElement("TgTThue", N(tax)),
                new XElement("TgTTTBSo", N(goods + tax))));

        var document = new XElement("HDon", new XElement("DLHDon", general, body));
        return new EInvoiceSourceFile($"{invoice.Series}_{invoice.No}.xml", Encoding.UTF8.GetBytes(document.ToString()));
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// The detail JSON the e-invoice portal returns for one invoice, with the keys and the value kinds it really
    /// uses: <c>shdon</c> is a number, the tax rate is printed per line, and the invoice date is local midnight
    /// written as 17:00Z of the day before.
    /// </summary>
    public static EInvoiceSourceFile PortalJson(
        Invoice invoice, string? issued = null, int status = 1, string? originalSeries = null, string? originalNo = null)
    {
        var groups = invoice.Lines.Where(l => l.Nature != 4)
            .GroupBy(l => l.Rate)
            .Select(g => (Rate: g.Key, Goods: g.Sum(l => l.Nature == 3 ? -l.Amount : l.Amount)))
            .Select(g => (g.Rate, g.Goods, Tax: Math.Round(g.Goods * Percent(g.Rate) / 100m, 0, MidpointRounding.AwayFromZero)))
            .ToList();
        var goods = groups.Sum(g => g.Goods);
        var tax = groups.Sum(g => g.Tax);

        var date = DateOnly.ParseExact(invoice.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        issued ??= date.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "T17:00:00Z";

        var payload = new
        {
            khmshdon = 1,
            khhdon = invoice.Series,
            shdon = InvoiceNumber(invoice.No),
            tdlap = issued,
            nbmst = invoice.SellerTaxCode,
            nbten = invoice.SellerName,
            nbdchi = "Địa chỉ người bán",
            nmmst = invoice.BuyerTaxCode,
            nmten = invoice.BuyerName,
            nmdchi = "Địa chỉ người mua",
            cqt = "9901",
            dvtte = "VND",
            tgia = 1.0m,
            thtttoan = "TM/CK",
            tgtcthue = goods,
            tgtthue = tax,
            tgtphi = (decimal?)null,
            tgtttbso = goods + tax,
            tthai = status,
            tthdclquan = invoice.Relation is not null || originalNo is not null,
            khmshdgoc = originalNo is null ? (int?)null : 1,
            khhdgoc = originalSeries,
            shdgoc = originalNo,
            tdlhdgoc = originalNo is null ? null : issued,
            hdhhdvu = invoice.Lines.Select((l, i) => new
            {
                stt = i + 1,
                ten = l.Name,
                ma = l.Code,
                dvtinh = l.Unit,
                tchat = l.Nature,
                sluong = 1m,
                dgia = l.Amount,
                stckhau = (decimal?)null,
                tlckhau = (decimal?)null,
                thtien = l.Amount,
                ltsuat = l.Rate,
                tsuat = Percent(l.Rate),
                tthue = (decimal?)null,
            }),
            thttltsuat = groups.Select(g => new { tsuat = g.Rate, thtien = g.Goods, tthue = g.Tax }),
        };

        return new EInvoiceSourceFile(
            $"portal_{invoice.Series}_{invoice.No}.json",
            JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions));
    }

    private static object InvoiceNumber(string no) =>
        int.TryParse(no, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : no;

    public sealed record SheetInvoice(
        string No, string PartnerTaxCode, string PartnerName, IReadOnlyList<Line> Lines, string Status = "Hóa đơn mới", bool HasDetail = true);

    /// <summary>The two sheets SlineEtax exports for one direction.</summary>
    public static EInvoiceSourceFile Workbook(bool sale, string companyTaxCode, IReadOnlyList<SheetInvoice> invoices)
    {
        using var workbook = new XLWorkbook();
        var prefix = sale ? "DauRa" : "DauVao";
        var partner = sale ? "người mua" : "người bán";
        var summary = workbook.AddWorksheet(prefix + "_TongHop");
        summary.Cell(1, 1).Value = $"Công ty Thử Bảng Kê - {companyTaxCode}";
        Row(summary, 3,
            "Số hóa đơn", "Ký hiệu", "Ngày lập", "MST " + partner, "Tên " + partner, "Tình trạng chi tiết", "Trạng thái",
            sale ? "Giá bán trước thuế (nguyên tệ)" : "Giá mua trước thuế (nguyên tệ)", "Thuế GTGT (nguyên tệ)", "Thành tiền (nguyên tệ)", "Tiền tệ gốc", "Tỷ giá");
        var detail = workbook.AddWorksheet(prefix + "_ChiTiet");
        Row(detail, 3,
            "Số hóa đơn", "Ký hiệu", "Mã số thuế", "Tính chất", "Hàng hóa/dịch vụ", "Đơn vị tính", "Số lượng", "Đơn giá (nguyên tệ)", "Chiết khấu",
            "Giá mua trước thuế (nguyên tệ)", "Thuế GTGT (nguyên tệ)", "Loại thuế suất");

        var summaryRow = 4;
        var detailRow = 4;
        foreach (var invoice in invoices)
        {
            // The export shows a discount line as negative.
            var signed = invoice.Lines.Select(l => (Line: l, Amount: l.Nature == 3 ? -l.Amount : l.Amount)).ToList();
            var goods = signed.Sum(x => x.Amount);
            var tax = signed.Sum(x => Math.Round(x.Amount * Percent(x.Line.Rate) / 100m, 0, MidpointRounding.AwayFromZero));
            Row(summary, summaryRow++,
                invoice.No, "C26TAA", "10/05/2026", invoice.PartnerTaxCode, invoice.PartnerName, invoice.HasDetail ? "Có chi tiết" : "Thiếu chi tiết",
                invoice.Status, N(goods), N(tax), N(goods + tax), "VND", "1");
            foreach (var (line, amount) in invoice.HasDetail ? signed : [])
            {
                Row(detail, detailRow++,
                    invoice.No, "C26TAA", sale ? string.Empty : invoice.PartnerTaxCode, line.Nature == 3 ? "Chiết khấu thương mại" : "Hàng hóa, dịch vụ",
                    line.Name, line.Unit, "1", N(line.Amount), "0", N(amount),
                    N(Math.Round(amount * Percent(line.Rate) / 100m, 0, MidpointRounding.AwayFromZero)), line.Rate);
            }
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new EInvoiceSourceFile("BangKe.xlsx", stream.ToArray());
    }

    private static void Row(IXLWorksheet sheet, int row, params string[] values)
    {
        for (var i = 0; i < values.Length; i++)
        {
            sheet.Cell(row, i + 1).Value = values[i];
        }
    }
}
