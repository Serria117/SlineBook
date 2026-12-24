using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using SlineBook.Application.EInvoices;
using SlineBook.Domain.EInvoices;

namespace SlineBook.Application.SlineStore;

/// <summary>
/// Turns a record of the store into what the import takes (ADR-076). With a usable detail JSON it is read like one
/// fetched from the portal; without one the invoice is made of the record's own fields, with no lines and no file, as
/// the poorest source so that any other replaces it. The record's status always wins over the JSON's <c>tthai</c>.
/// </summary>
public sealed class StoreInvoiceMapper(IEInvoiceReader reader)
{
    /// <summary>A result of kind <see cref="EInvoiceSourceKind.Spreadsheet"/> is one made without detail.</summary>
    public ReadEInvoice Map(StoreInvoice record, IReadOnlyList<StoreRelation> relations)
    {
        var fileName = FileName(record);
        var status = StatusOf(record.Status);
        var relation = relations
            .Where(r => r.SourceInvoiceKey == record.Key)
            .Select(Related)
            .FirstOrDefault(r => r is not null);

        if (ReadDetail(fileName, record, status) is { } detail)
        {
            var content = detail.Content!;
            if (relation is not null)
            {
                content = content with { Related = Merge(relation, content.Related) };
            }

            return detail with { Content = content };
        }

        return FromRecord(fileName, record, status, relation);
    }

    public static bool TryDate(string? text, out DateOnly date) =>
        DateOnly.TryParseExact(
            text is { Length: >= 10 } ? text[..10] : text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    /// <summary>The store's status name (or number) as the portal's <c>tthai</c>; null when unknown.</summary>
    public static int? StatusOf(string? status) => status?.Trim().ToUpperInvariant() switch
    {
        "ORIGINAL" or "1" => 1,
        "REPLACEMENT" or "2" => 2,
        "ADJUSTMENT" or "3" => 3,
        "REPLACED" or "4" => 4,
        "ADJUSTED" or "5" => 5,
        "CANCELED" or "CANCELLED" or "6" => 6,
        _ => null,
    };

    /// <summary>A relation the invoice keeps: replacement or adjustment with the original's number.</summary>
    public static EInvoiceRelatedContent? Related(StoreRelation relation)
    {
        var kind = relation.RelationType?.Trim().ToUpperInvariant() switch
        {
            "ADJUSTMENT" or "1" => EInvoiceRelation.Adjustment,
            "REPLACEMENT" or "2" => EInvoiceRelation.Replacement,
            _ => EInvoiceRelation.None,
        };
        if (kind == EInvoiceRelation.None || string.IsNullOrWhiteSpace(relation.TargetShdon))
        {
            return null;
        }

        return new EInvoiceRelatedContent(
            kind,
            Blank(relation.TargetKhmshdon),
            Blank(relation.TargetKhhdon),
            relation.TargetShdon.Trim(),
            TryDate(relation.TargetInvoiceDate, out var date) ? date : null);
    }

    private static EInvoiceRelatedContent Merge(EInvoiceRelatedContent store, EInvoiceRelatedContent? detail) =>
        detail is not null && EInvoice.NormalizeInvoiceNo(detail.InvoiceNo) == EInvoice.NormalizeInvoiceNo(store.InvoiceNo)
            ? store with
            {
                TemplateCode = store.TemplateCode ?? detail.TemplateCode,
                Series = store.Series ?? detail.Series,
                InvoiceDate = store.InvoiceDate ?? detail.InvoiceDate,
            }
            : store;

    /// <summary>The detail JSON read with the record's status, or null when it cannot be used.</summary>
    private ReadEInvoice? ReadDetail(string fileName, StoreInvoice record, int? status)
    {
        if (record.DetailJson is not { Length: > 0 } raw)
        {
            return null;
        }

        var input = status is { } value ? WithStatus(raw, value) : raw;
        if (input is null
            || reader.Read(new EInvoiceSourceFile(fileName, input)) is not [{ Content: { } content } read])
        {
            return null;
        }

        // Without the lines the store could not fetch, the JSON would be kept for good and never completed.
        var complete = content.Lines.Count > 0 || string.Equals(record.DetailStatus, "Ok", StringComparison.OrdinalIgnoreCase);
        if (!complete || !SameInvoice(record, content))
        {
            return null;
        }

        if (content.TemplateCode.Length == 0)
        {
            content = content with { TemplateCode = record.Khmshdon?.Trim() ?? string.Empty };
        }

        // The file kept is the store's JSON as it came, not the copy with the status written in.
        return read with { Content = content, RawSource = raw };
    }

    private static byte[]? WithStatus(byte[] json, int status)
    {
        try
        {
            if (JsonNode.Parse(json) is not JsonObject root)
            {
                return null;
            }

            foreach (var name in root.Select(p => p.Key).Where(k => k.Equals("tthai", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                root.Remove(name);
            }

            root["tthai"] = status;
            return JsonSerializer.SerializeToUtf8Bytes(root);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            // Not JSON, or a property written twice.
            return null;
        }
    }

    private static bool SameInvoice(StoreInvoice record, EInvoiceContent content)
    {
        var seller = EInvoice.NormalizeTaxCode(record.SellerTaxCode);
        return (seller.Length == 0 || seller == EInvoice.NormalizeTaxCode(content.SellerTaxCode))
            && string.Equals(record.Khhdon?.Trim(), content.Series.Trim(), StringComparison.OrdinalIgnoreCase)
            && EInvoice.NormalizeInvoiceNo(record.Shdon) == EInvoice.NormalizeInvoiceNo(content.InvoiceNo);
    }

    private static ReadEInvoice FromRecord(string fileName, StoreInvoice record, int? status, EInvoiceRelatedContent? relation)
    {
        if (!TryDate(record.InvoiceDate, out var date))
        {
            return new ReadEInvoice(fileName, [], null, EInvoiceTexts.Unreadable, EInvoiceSourceKind.Spreadsheet);
        }

        var issues = EInvoiceIssues.MissingDetail | status switch
        {
            4 => EInvoiceIssues.Replaced,
            6 => EInvoiceIssues.Canceled,
            2 or 3 => EInvoiceIssues.RelatedInvoice,
            _ => EInvoiceIssues.None,
        };
        var content = new EInvoiceContent(
            XmlVersion: null,
            TemplateCode: record.Khmshdon ?? string.Empty,
            Series: record.Khhdon ?? string.Empty,
            InvoiceNo: record.Shdon ?? string.Empty,
            InvoiceDate: date,
            TaxAuthorityCode: record.CqtCode,
            Currency: Blank(record.Currency) ?? "VND",
            ExchangeRate: record.ExchangeRate == 0m ? 1m : record.ExchangeRate,
            PaymentMethodText: null,
            SellerTaxCode: record.SellerTaxCode ?? string.Empty,
            SellerName: record.SellerName ?? string.Empty,
            SellerAddress: record.SellerAddress,
            BuyerTaxCode: record.BuyerTaxCode,
            BuyerName: record.BuyerName,
            TotalBeforeTax: record.TotalAmountBeforeTax,
            TotalTax: record.TotalTaxAmount,
            TotalFee: record.TotalFeeAmount,
            TotalAmount: record.TotalAmount,
            Related: relation,
            Lines: [],
            Taxes: [],
            BuyerAddress: record.BuyerAddress,
            SourceIssues: issues,
            PortalStatus: status);
        return new ReadEInvoice(fileName, [], content, null, EInvoiceSourceKind.Spreadsheet);
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string FileName(StoreInvoice record)
    {
        static string Safe(string? part) => new((part ?? string.Empty).Where(c => char.IsAsciiLetterOrDigit(c) || c == '-').ToArray());

        return $"kho-sline_{Safe(record.Khhdon)}_{Safe(record.Shdon)}.json";
    }
}
