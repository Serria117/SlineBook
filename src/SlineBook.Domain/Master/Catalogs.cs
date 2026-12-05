using SlineBook.Domain.Common;

namespace SlineBook.Domain.Master;

/// <summary>
/// Stored accounting regime package (content is the package JSON). Filled from SlineBook.Regimes in P3.
/// </summary>
public sealed class RegimePackageRecord : Entity
{
    private RegimePackageRecord()
    {
    }

    public RegimePackageRecord(string code, string version, string name, string contentJson)
    {
        Code = code;
        Version = version;
        Name = name;
        ContentJson = contentJson;
        ImportedAt = DateTimeOffset.UtcNow;
    }

    public string Code { get; private set; } = string.Empty;

    public string Version { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string ContentJson { get; private set; } = string.Empty;

    public DateTimeOffset ImportedAt { get; private set; }
}

/// <summary>
/// Administrative unit (province / ward) with a validity period, so historical codes stay readable.
/// Seeded only from a source file supplied by the owner (never invented).
/// </summary>
public sealed class AdminUnit
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>1 = province/city, 2 = ward/commune (new two-level structure); older levels kept for history.</summary>
    public int Level { get; set; }

    public string? ParentCode { get; set; }

    public DateOnly ValidFrom { get; set; }

    public DateOnly? ValidTo { get; set; }
}

/// <summary>Bank catalogue. Seeded only from a source file supplied by the owner.</summary>
public sealed class Bank
{
    public string Code { get; set; } = string.Empty;

    public string ShortName { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}

/// <summary>Currency (ISO 4217).</summary>
public sealed class Currency
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public int DecimalPlaces { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>Key/value system configuration stored in master.</summary>
public sealed class SystemSetting
{
    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;
}

/// <summary>
/// Upgrade log of a database (master or dataset): which application version applied which migrations.
/// The same table exists in both kinds of databases.
/// </summary>
public sealed class SchemaInfo
{
    public long Id { get; set; }

    public string AppVersion { get; set; } = string.Empty;

    public string LastMigration { get; set; } = string.Empty;

    public DateTimeOffset AppliedAt { get; set; }

    public string? AppliedBy { get; set; }
}
