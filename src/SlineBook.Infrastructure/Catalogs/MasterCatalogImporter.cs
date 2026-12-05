using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Persistence;
using SlineBook.Domain.Master;

namespace SlineBook.Infrastructure.Catalogs;

/// <summary>
/// Loads the shared catalogs of <c>sline_master</c> from CSV files supplied by the owner (brief §7.3: never invented).
/// UTF-8, comma separated, first line is the header (column names below, any order, extra columns ignored).
/// <list type="bullet">
/// <item>Administrative units: <c>code,name,level,parent_code,valid_from,valid_to</c> (level 1 = tỉnh/thành phố,
/// 2 = phường/xã; dates yyyy-MM-dd, valid_to empty when still in force).</item>
/// <item>Banks: <c>code,short_name,name</c> (optional <c>is_active</c>).</item>
/// </list>
/// Rows are upserted by code; rows missing from the file are left unchanged.
/// </summary>
public sealed class MasterCatalogImporter(IMasterDbContextFactory masterFactory)
{
    public async Task<int> ImportAdminUnitsAsync(string csv, CancellationToken cancellationToken = default)
    {
        var rows = Csv.Parse(csv);
        await using var db = masterFactory.Create();
        var existing = await db.AdminUnits.ToDictionaryAsync(u => u.Code, StringComparer.Ordinal, cancellationToken);
        foreach (var row in rows)
        {
            var code = row.Required("code");
            if (!existing.TryGetValue(code, out var unit))
            {
                unit = new AdminUnit { Code = code };
                db.AdminUnits.Add(unit);
                existing[code] = unit;
            }

            unit.Name = row.Required("name");
            unit.Level = int.Parse(row.Required("level"), CultureInfo.InvariantCulture);
            unit.ParentCode = row.Optional("parent_code");
            unit.ValidFrom = row.Optional("valid_from") is { } from ? DateOnly.ParseExact(from, "yyyy-MM-dd", CultureInfo.InvariantCulture) : DateOnly.MinValue;
            unit.ValidTo = row.Optional("valid_to") is { } to ? DateOnly.ParseExact(to, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null;
        }

        await db.SaveChangesAsync(cancellationToken);
        return rows.Count;
    }

    public async Task<int> ImportBanksAsync(string csv, CancellationToken cancellationToken = default)
    {
        var rows = Csv.Parse(csv);
        await using var db = masterFactory.Create();
        var existing = await db.Banks.ToDictionaryAsync(b => b.Code, StringComparer.Ordinal, cancellationToken);
        foreach (var row in rows)
        {
            var code = row.Required("code");
            if (!existing.TryGetValue(code, out var bank))
            {
                bank = new Bank { Code = code };
                db.Banks.Add(bank);
                existing[code] = bank;
            }

            bank.ShortName = row.Required("short_name");
            bank.Name = row.Required("name");
            bank.IsActive = row.Optional("is_active") is not { } active || active is "1" or "true" or "TRUE";
        }

        await db.SaveChangesAsync(cancellationToken);
        return rows.Count;
    }
}

/// <summary>Minimal RFC 4180 reader (quoted fields, doubled quotes, commas and line breaks inside quotes).</summary>
public static class Csv
{
    public sealed class Row(int line, IReadOnlyDictionary<string, string> values)
    {
        public int Line { get; } = line;

        public string Required(string column) =>
            Optional(column) ?? throw new InvalidDataException($"Dòng {Line}: thiếu giá trị cột \"{column}\".");

        public string? Optional(string column) =>
            values.TryGetValue(column, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
    }

    public static IReadOnlyList<Row> Parse(string text)
    {
        var records = Records(text.TrimStart('\uFEFF')).ToList();
        if (records.Count == 0)
        {
            return [];
        }

        var header = records[0].Fields.Select(h => h.Trim().ToLowerInvariant()).ToArray();
        return records.Skip(1)
            .Where(r => r.Fields.Any(f => !string.IsNullOrWhiteSpace(f)))
            .Select(r => new Row(r.Line, header
                .Select((name, i) => (name, value: i < r.Fields.Count ? r.Fields[i] : string.Empty))
                .GroupBy(x => x.name)
                .ToDictionary(g => g.Key, g => g.First().value, StringComparer.Ordinal)))
            .ToList();
    }

    private static IEnumerable<(int Line, List<string> Fields)> Records(string text)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        var line = 1;
        var recordLine = 1;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    inQuotes = false;
                }
                else
                {
                    if (c == '\n')
                    {
                        line++;
                    }

                    field.Append(c);
                }
            }
            else if (c == '"')
            {
                inQuotes = true;
            }
            else if (c == ',')
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else if (c is '\n' or '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                fields.Add(field.ToString());
                field.Clear();
                yield return (recordLine, fields);
                fields = [];
                line++;
                recordLine = line;
            }
            else
            {
                field.Append(c);
            }
        }

        if (field.Length > 0 || fields.Count > 0)
        {
            fields.Add(field.ToString());
            yield return (recordLine, fields);
        }
    }
}
