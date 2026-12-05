using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Persistence;
using SlineBook.Domain.Master;

namespace SlineBook.Infrastructure.Catalogs;

/// <summary>
/// Loads the shared catalogs of <c>sline_master</c> from the JSON files supplied by the owner (brief §7.3: never
/// invented). The files in <c>docs/</c> are embedded and seeded when the master tables are empty; the DevTool
/// commands load a newer file of the same shape.
/// <list type="bullet">
/// <item>Administrative units: <c>{ thong_tin: { hieu_luc }, tinh_thanh: [ { ma, ten, xa_phuong: [ { ma, ten } ] } ] }</c>.
/// The file is a full snapshot: units are valid from <c>hieu_luc</c>, and units missing from a newer file are
/// closed the day before it.</item>
/// <item>Banks: every list property except <c>thong_tin</c> holds <c>{ ten_day_du, ten_tieng_anh, ten_viet_tat,
/// ma_vietqr }</c>. Code = <c>ma_vietqr</c>, else <c>ten_viet_tat</c>; entries with neither (foreign bank branches)
/// are skipped and can still be typed as a bank name on the partner form.</item>
/// </list>
/// </summary>
public sealed class MasterCatalogImporter(IMasterDbContextFactory masterFactory)
{
    public const string AdminUnitsResource = "SlineBook.Catalogs.AdminUnits.json";
    public const string BanksResource = "SlineBook.Catalogs.Banks.json";

    public async Task<CatalogImportResult> ImportAdminUnitsAsync(string json, CancellationToken cancellationToken = default)
    {
        await using var db = masterFactory.Create();
        var result = await ApplyAdminUnitsAsync(db, json, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return result;
    }

    public async Task<CatalogImportResult> ImportBanksAsync(string json, CancellationToken cancellationToken = default)
    {
        await using var db = masterFactory.Create();
        var result = await ApplyBanksAsync(db, json, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return result;
    }

    /// <summary>Seeds the embedded catalogs into empty tables (called while the master database is initialized).</summary>
    public static async Task SeedBuiltInAsync(IMasterDbContext db, CancellationToken cancellationToken = default)
    {
        if (!await db.AdminUnits.AnyAsync(cancellationToken))
        {
            await ApplyAdminUnitsAsync(db, ReadResource(AdminUnitsResource), cancellationToken);
        }

        if (!await db.Banks.AnyAsync(cancellationToken))
        {
            await ApplyBanksAsync(db, ReadResource(BanksResource), cancellationToken);
        }
    }

    public static string ReadResource(string name)
    {
        using var stream = typeof(MasterCatalogImporter).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Missing embedded catalog {name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static async Task<CatalogImportResult> ApplyAdminUnitsAsync(IMasterDbContext db, string json, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var effective = DateOnly.ParseExact(
            root.GetProperty("thong_tin").GetProperty("hieu_luc").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);

        var units = new List<(string Code, string Name, int Level, string? Parent)>();
        foreach (var province in root.GetProperty("tinh_thanh").EnumerateArray())
        {
            var code = Text(province, "ma")!;
            units.Add((code, Text(province, "ten")!, 1, null));
            units.AddRange(province.GetProperty("xa_phuong").EnumerateArray()
                .Select(ward => (Text(ward, "ma")!, Text(ward, "ten")!, 2, (string?)code)));
        }

        // Current row of each code; a unit keeps its original ValidFrom (part of the key) while it stays in force.
        var current = (await db.AdminUnits.ToListAsync(cancellationToken))
            .Where(u => u.ValidTo is null)
            .ToDictionary(u => u.Code, StringComparer.Ordinal);
        var inFile = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (code, name, level, parent) in units)
        {
            inFile.Add(code);
            if (!current.TryGetValue(code, out var unit))
            {
                unit = new AdminUnit { Code = code, ValidFrom = effective };
                db.AdminUnits.Add(unit);
                current[code] = unit;
            }

            unit.Name = name;
            unit.Level = level;
            unit.ParentCode = parent;
        }

        var closed = 0;
        foreach (var unit in current.Values.Where(u => !inFile.Contains(u.Code) && u.ValidFrom < effective))
        {
            unit.ValidTo = effective.AddDays(-1);
            closed++;
        }

        return new CatalogImportResult(units.Count, 0, closed);
    }

    public static async Task<CatalogImportResult> ApplyBanksAsync(IMasterDbContext db, string json, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(json);
        var existing = await db.Banks.ToDictionaryAsync(b => b.Code, StringComparer.Ordinal, cancellationToken);
        var imported = 0;
        var skipped = 0;
        foreach (var group in document.RootElement.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Array))
        {
            foreach (var entry in group.Value.EnumerateArray())
            {
                var shortName = Text(entry, "ten_viet_tat");
                var code = Text(entry, "ma_vietqr") ?? shortName;
                var name = Text(entry, "ten_day_du") ?? Text(entry, "ten_tieng_anh");
                if (code is null || name is null)
                {
                    skipped++;
                    continue;
                }

                code = code.ToUpperInvariant();
                if (!existing.TryGetValue(code, out var bank))
                {
                    bank = new Bank { Code = code };
                    db.Banks.Add(bank);
                    existing[code] = bank;
                }

                bank.ShortName = shortName ?? code;
                bank.Name = name;
                bank.IsActive = true;
                imported++;
            }
        }

        return new CatalogImportResult(imported, skipped, 0);
    }

    private static string? Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!.Trim()
            : null;
}

/// <summary>Rows loaded, entries skipped (no code), units closed because a newer snapshot no longer lists them.</summary>
public sealed record CatalogImportResult(int Imported, int Skipped, int Closed);
