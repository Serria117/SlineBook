using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using SlineBook.Application.EInvoices;
using SlineBook.Domain.EInvoices;

namespace SlineBook.Infrastructure.EInvoices;

/// <summary>
/// Reads Vietnamese e-invoice XML (data versions 2.0.0 and 2.1.0 seen in the samples), alone or inside a ZIP.
/// The files come from outside, so DTDs are refused and sizes are limited. Signatures are not verified (ADR-056).
/// </summary>
public sealed class EInvoiceXmlReader : IEInvoiceReader
{
    private const int MaxXmlBytes = 5 * 1024 * 1024;
    private const int MaxZipEntries = 2000;
    private const long MaxZipTotalBytes = 200L * 1024 * 1024;

    public IReadOnlyList<ReadEInvoice> Read(EInvoiceSourceFile file) =>
        Path.GetExtension(file.FileName).Equals(".zip", StringComparison.OrdinalIgnoreCase)
            ? ReadZip(file)
            : [ReadXml(file.FileName, file.Content)];

    private static List<ReadEInvoice> ReadZip(EInvoiceSourceFile file)
    {
        var results = new List<ReadEInvoice>();
        try
        {
            using var archive = new ZipArchive(new MemoryStream(file.Content), ZipArchiveMode.Read);
            var entries = archive.Entries.Where(e => e.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).ToList();
            if (entries.Count == 0)
            {
                return [Failed(file.FileName, [], "Tệp ZIP không chứa tệp XML nào.")];
            }

            if (entries.Count > MaxZipEntries)
            {
                return [Failed(file.FileName, [], $"Tệp ZIP có hơn {MaxZipEntries} hóa đơn, hãy chia nhỏ.")];
            }

            long total = 0;
            foreach (var entry in entries)
            {
                var name = $"{file.FileName}/{entry.FullName}";

                // The declared length is checked first; the copy below is limited too, as a ZIP may lie about it.
                var content = entry.Length <= MaxXmlBytes ? ReadLimited(entry) : null;
                if (content is null)
                {
                    results.Add(Failed(name, [], "Tệp XML quá lớn."));
                    continue;
                }

                total += content.Length;
                if (total > MaxZipTotalBytes)
                {
                    results.Add(Failed(file.FileName, [], "Tệp ZIP giải nén ra quá lớn, hãy chia nhỏ."));
                    break;
                }

                results.Add(ReadXml(name, content));
            }
        }
        catch (InvalidDataException)
        {
            results.Add(Failed(file.FileName, [], "Tệp ZIP bị hỏng hoặc không đọc được."));
        }

        return results;
    }

    private static byte[]? ReadLimited(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + read > MaxXmlBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static ReadEInvoice ReadXml(string name, byte[] xml)
    {
        if (xml.Length > MaxXmlBytes)
        {
            return Failed(name, [], "Tệp XML quá lớn.");
        }

        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var reader = XmlReader.Create(new MemoryStream(xml), settings);
            var document = XDocument.Load(reader);
            return new ReadEInvoice(name, xml, Parse(document.Root!), null);
        }
        catch (XmlException)
        {
            return Failed(name, xml, "Tệp không phải XML hợp lệ.");
        }
        catch (FormatException ex)
        {
            return Failed(name, xml, ex.Message);
        }
    }

    private static ReadEInvoice Failed(string name, byte[] xml, string error) => new(name, xml, null, error);

    private static EInvoiceContent Parse(XElement root)
    {
        var data = root.DescendantsAndSelf().FirstOrDefault(e => e.Name.LocalName == "DLHDon")
            ?? throw new FormatException("Tệp XML không phải hóa đơn điện tử (không có thẻ DLHDon).");
        var general = Child(data, "TTChung") ?? throw new FormatException("Hóa đơn thiếu phần thông tin chung (TTChung).");
        var body = Child(data, "NDHDon") ?? throw new FormatException("Hóa đơn thiếu phần nội dung (NDHDon).");
        var seller = Child(body, "NBan");
        var buyer = Child(body, "NMua");
        var totals = Child(body, "TToan");

        var dateText = Text(general, "NLap");
        if (dateText is not { Length: >= 10 }
            || !DateOnly.TryParseExact(dateText[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            throw new FormatException("Hóa đơn thiếu hoặc sai ngày lập (NLap).");
        }

        var lines = (Child(body, "DSHHDVu")?.Elements().Where(e => e.Name.LocalName == "HHDVu") ?? [])
            .Select((line, index) => new EInvoiceLineContent(
                index + 1,
                int.TryParse(Text(line, "TChat"), NumberStyles.None, CultureInfo.InvariantCulture, out var nature) ? nature : null,
                Text(line, "MHHDVu"),
                Text(line, "THHDVu") ?? string.Empty,
                Text(line, "DVTinh"),
                Number(line, "SLuong"),
                Number(line, "DGia"),
                Number(line, "TLCKhau"),
                Number(line, "STCKhau") ?? 0m,
                Number(line, "ThTien") ?? 0m,
                Text(line, "TSuat")))
            .ToList();

        var taxes = (Child(totals, "THTTLTSuat")?.Elements().Where(e => e.Name.LocalName == "LTSuat") ?? [])
            .Select(t => new EInvoiceTaxContent(Text(t, "TSuat") ?? string.Empty, Number(t, "ThTien") ?? 0m, Number(t, "TThue") ?? 0m))
            .ToList();

        var fees = (Child(totals, "DSLPhi")?.Elements().Where(e => e.Name.LocalName == "LPhi") ?? [])
            .Sum(f => Number(f, "TPhi") ?? 0m);
        var total = Number(totals, "TgTTTBSo") ?? throw new FormatException("Hóa đơn thiếu tổng tiền thanh toán (TgTTTBSo).");
        var tax = Number(totals, "TgTThue") ?? 0m;

        return new EInvoiceContent(
            Text(general, "PBan"),
            Text(general, "KHMSHDon") ?? string.Empty,
            Text(general, "KHHDon") ?? string.Empty,
            Text(general, "SHDon") ?? string.Empty,
            date,
            root.DescendantsAndSelf().FirstOrDefault(e => e.Name.LocalName == "MCCQT")?.Value.Trim(),
            Text(general, "DVTTe") ?? "VND",
            Number(general, "TGia") ?? 1m,
            Text(general, "HTTToan"),
            Text(seller, "MST") ?? string.Empty,
            Text(seller, "Ten") ?? string.Empty,
            Text(seller, "DChi"),
            Text(buyer, "MST"),
            Text(buyer, "Ten") ?? Text(buyer, "HVTNMHang"),
            Number(totals, "TgTCThue") ?? total - tax - fees,
            tax,
            fees,
            total,
            Related(general),
            lines,
            taxes,
            Text(buyer, "DChi"));
    }

    /// <summary>Some issuers write an empty related-invoice block on an ordinary invoice; that is not a relation.</summary>
    private static EInvoiceRelatedContent? Related(XElement general)
    {
        var related = Child(general, "TTHDLQuan");
        var kind = Text(related, "TCHDon");
        var number = Text(related, "SHDCLQuan");
        if (kind is null && number is null)
        {
            return null;
        }

        var dateText = Text(related, "NLHDCLQuan");
        return new EInvoiceRelatedContent(
            // 1 = replacement, 2 = adjustment (the same reading as SlineEtax).
            kind == "1" ? EInvoiceRelation.Replacement : EInvoiceRelation.Adjustment,
            Text(related, "KHMSHDCLQuan"),
            Text(related, "KHHDCLQuan"),
            number,
            dateText is { Length: >= 10 }
                && DateOnly.TryParseExact(dateText[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date
                : null);
    }

    private static XElement? Child(XElement? parent, string name) => parent?.Elements().FirstOrDefault(e => e.Name.LocalName == name);

    private static string? Text(XElement? parent, string name)
    {
        var value = Child(parent, name)?.Value.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static decimal? Number(XElement? parent, string name)
    {
        var text = Text(parent, name);
        if (text is null)
        {
            return null;
        }

        return decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new FormatException($"Hóa đơn có số không đọc được ở thẻ {name}: \"{text}\".");
    }
}
