using System.Globalization;
using System.Text.Json;
using SlineBook.Application.EInvoices;
using SlineBook.Domain.EInvoices;

namespace SlineBook.Infrastructure.Portal.Gdt;

/// <summary>
/// Reads the detail JSON that hoadondientu.gdt.gov.vn returns for one invoice. It carries the whole TT78 model —
/// currency, fees, lines, tax per rate, the invoice it refers to — so an invoice can be taken in without the
/// original XML, which the portal only has when the seller filed one (ADR-062).
/// <para>
/// Keys are matched without regard to case and values may be numbers or strings: the portal mixes both
/// (<c>shdon</c> is a number, <c>khmshdon</c> is sometimes a number and sometimes a string).
/// </para>
/// </summary>
public static class PortalInvoiceJsonReader
{
    /// <summary>Vietnam has no daylight saving, so a fixed offset is exact and needs no time zone database.</summary>
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    /// <summary>Reads one invoice; a failure keeps the raw JSON so nothing is lost.</summary>
    public static ReadEInvoice Read(string fileName, ReadOnlyMemory<byte> json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !Has(root, "shdon", "khhdon", "nbmst"))
            {
                return Failed(fileName, json, "Phản hồi không chứa dữ liệu hóa đơn.");
            }

            return new ReadEInvoice(fileName, [], Parse(root), null, EInvoiceSourceKind.PortalJson, json.ToArray());
        }
        catch (JsonException)
        {
            return Failed(fileName, json, "Dữ liệu hóa đơn không phải JSON hợp lệ.");
        }
        catch (FormatException ex)
        {
            return Failed(fileName, json, ex.Message);
        }
    }

    private static EInvoiceContent Parse(JsonElement root)
    {
        var dateText = Text(root, "tdlap")
            ?? throw new FormatException("Hóa đơn thiếu ngày lập (tdlap).");
        if (!DateTimeOffset.TryParse(dateText, CultureInfo.InvariantCulture, DateTimeStyles.None, out var issued))
        {
            throw new FormatException("Hóa đơn có ngày lập không đọc được (tdlap).");
        }

        // `tdlap` is an instant, not a date: the portal writes local midnight as 17:00Z of the day before, so the
        // day must be taken in Vietnam time or every invoice moves back one day (and crosses month ends).
        var invoiceDate = DateOnly.FromDateTime(issued.ToOffset(VietnamOffset).DateTime);

        var lines = new List<EInvoiceLineContent>();
        var position = 0;
        foreach (var item in Array(root, "hdhhdvu"))
        {
            position++;
            lines.Add(new EInvoiceLineContent(
                Int(item, "stt") ?? position,
                Int(item, "tchat"),
                Text(item, "ma", "mhhdvu"),
                Text(item, "ten", "thhdvu") ?? string.Empty,
                Text(item, "dvtinh", "dvt"),
                Amount(item, "sluong", "sl"),
                Amount(item, "dgia", "dg"),
                Amount(item, "tlckhau"),
                Amount(item, "stckhau", "ck") ?? 0m,
                Amount(item, "thtien", "tt") ?? 0m,
                VatRateTextOf(item)));
        }

        var taxes = Array(root, "thttltsuat")
            .Select(t => new EInvoiceTaxContent(
                Text(t, "tsuat") ?? string.Empty,
                Amount(t, "thtien") ?? 0m,
                Amount(t, "tthue") ?? 0m))
            .ToList();

        var total = Amount(root, "tgtttbso") ?? 0m;
        var tax = Amount(root, "tgtthue") ?? 0m;
        var fees = Amount(root, "tgtphi") ?? 0m;

        // `tthai`: 1 new, 2 replacement, 3 adjustment, 4 replaced, 5 adjusted, 6 canceled. The rule comes from
        // SlineEtax, whose values were checked against the portal.
        int? status = Amount(root, "tthai") is { } statusValue ? (int)statusValue : null;
        var related = Related(root, status);
        var issues = IssuesOf(root, status, related);

        return new EInvoiceContent(
            XmlVersion: null,
            TemplateCode: Text(root, "khmshdon") ?? string.Empty,
            Series: Text(root, "khhdon") ?? string.Empty,
            InvoiceNo: Text(root, "shdon") ?? string.Empty,
            InvoiceDate: invoiceDate,
            TaxAuthorityCode: Text(root, "cqt"),
            Currency: Text(root, "dvtte") ?? "VND",
            ExchangeRate: Amount(root, "tgia") ?? 1m,
            PaymentMethodText: Text(root, "thtttoan", "htttoan"),
            SellerTaxCode: Text(root, "nbmst") ?? string.Empty,
            SellerName: Text(root, "nbten") ?? string.Empty,
            SellerAddress: Text(root, "nbdchi"),
            BuyerTaxCode: Text(root, "nmmst"),
            BuyerName: Text(root, "nmten"),
            TotalBeforeTax: Amount(root, "tgtcthue") ?? total - tax - fees,
            TotalTax: tax,
            TotalFee: fees,
            TotalAmount: total,
            Related: related,
            Lines: lines,
            Taxes: taxes,
            BuyerAddress: Text(root, "nmdchi"),
            FromSpreadsheet: false,
            SourceIssues: issues,
            PortalStatus: status);
    }

    /// <summary>The invoice this one replaces or adjusts, when the status says there is one.</summary>
    private static EInvoiceRelatedContent? Related(JsonElement root, int? status)
    {
        if (status is not (2 or 3))
        {
            return null;
        }

        var number = Text(root, "shdgoc");
        if (string.IsNullOrWhiteSpace(number))
        {
            return null;
        }

        DateOnly? date = null;
        if (Text(root, "tdlhdgoc") is { } dateText
            && DateTimeOffset.TryParse(dateText, CultureInfo.InvariantCulture, DateTimeStyles.None, out var issued))
        {
            date = DateOnly.FromDateTime(issued.ToOffset(VietnamOffset).DateTime);
        }

        return new EInvoiceRelatedContent(
            status == 2 ? EInvoiceRelation.Replacement : EInvoiceRelation.Adjustment,
            Text(root, "khmshdgoc"),
            Text(root, "khhdgoc"),
            number,
            date);
    }

    /// <summary>What the status says about this invoice; a related invoice it cannot name is still flagged.</summary>
    private static EInvoiceIssues IssuesOf(JsonElement root, int? status, EInvoiceRelatedContent? related)
    {
        var issues = status switch
        {
            4 => EInvoiceIssues.Replaced,
            6 => EInvoiceIssues.Canceled,
            _ => EInvoiceIssues.None,
        };

        if (related is null && ((status is 2 or 3) || RefersToAnotherInvoice(root)))
        {
            issues |= EInvoiceIssues.RelatedInvoice;
        }

        return issues;
    }

    private static string? VatRateTextOf(JsonElement line)
    {
        // The line carries the printed rate ("KKKNT", "8%") next to the number; the text is the one that tells
        // exempt and undeclared apart.
        if (Text(line, "ltsuat") is { Length: > 0 } name)
        {
            return name;
        }

        return Amount(line, "tsuat", "ts") is { } percent
            ? percent.ToString("0.##", CultureInfo.InvariantCulture) + "%"
            : null;
    }

    private static bool RefersToAnotherInvoice(JsonElement root) =>
        Find(root, "tthdclquan") switch
        {
            { ValueKind: JsonValueKind.True } => true,
            { ValueKind: JsonValueKind.Number } value => value.TryGetDecimal(out var number) && number != 0m,
            _ => false,
        };

    private static ReadEInvoice Failed(string fileName, ReadOnlyMemory<byte> json, string reason) =>
        new(fileName, [], null, reason, EInvoiceSourceKind.PortalJson, json.ToArray());

    private static bool Has(JsonElement element, params string[] names) =>
        names.Any(name => Find(element, name) is not null);

    private static JsonElement? Find(JsonElement element, string name)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        return null;
    }

    private static string? Text(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (Find(element, name) is not { } value)
            {
                continue;
            }

            var text = value.ValueKind switch
            {
                JsonValueKind.String => value.GetString()?.Trim(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null,
            };

            if (!string.IsNullOrEmpty(text))
            {
                return text;
            }
        }

        return null;
    }

    private static decimal? Amount(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (Find(element, name) is not { } value)
            {
                continue;
            }

            if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number))
            {
                return number;
            }

            if (value.ValueKind == JsonValueKind.String
                && decimal.TryParse(value.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed;
            }
        }

        return null;
    }

    private static int? Int(JsonElement element, params string[] names) =>
        Amount(element, names) is { } value ? (int)value : null;

    private static JsonElement.ArrayEnumerator Array(JsonElement element, string name) =>
        Find(element, name) is { ValueKind: JsonValueKind.Array } value ? value.EnumerateArray() : default;
}
