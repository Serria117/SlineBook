using System.Security.Cryptography;
using SlineBook.Domain.TaxCodes;

namespace SlineBook.Domain.Datasets;

/// <summary>
/// Generates the physical database name of a dataset (decision 2026-12-05):
/// <c>sline_c_&lt;MST&gt;</c> ("-" becomes "_"); when that name is taken, <c>_02</c>, <c>_03</c>… is appended.
/// Without a tax code the name is <c>sline_c_&lt;8 random [a-z0-9]&gt;</c>.
/// </summary>
public static class DatabaseNaming
{
    public const string MasterDatabaseName = "sline_master";
    public const string DatasetPrefix = "sline_c_";
    private const string RandomAlphabet = "abcdefghijklmnopqrstuvwxyz0123456789";
    private const int MaxSuffix = 99;

    /// <summary>Base name before de-duplication.</summary>
    public static string BaseName(TaxCode? taxCode) =>
        taxCode is null
            ? DatasetPrefix + RandomPart(8)
            : DatasetPrefix + taxCode.Value.Replace('-', '_');

    /// <summary>
    /// First free name for <paramref name="taxCode"/> given the database names that already exist on the server.
    /// </summary>
    public static string NextAvailable(TaxCode? taxCode, IReadOnlySet<string> existingNames)
    {
        ArgumentNullException.ThrowIfNull(existingNames);

        if (taxCode is null)
        {
            // Collisions are practically impossible, but retry anyway.
            for (var attempt = 0; attempt < 10; attempt++)
            {
                var candidate = BaseName(null);
                if (!existingNames.Contains(candidate))
                {
                    return candidate;
                }
            }

            throw new InvalidOperationException("Could not generate a unique random database name.");
        }

        var baseName = BaseName(taxCode);
        if (!existingNames.Contains(baseName))
        {
            return baseName;
        }

        for (var suffix = 2; suffix <= MaxSuffix; suffix++)
        {
            var candidate = $"{baseName}_{suffix:00}";
            if (!existingNames.Contains(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException($"More than {MaxSuffix} datasets already exist for tax code {taxCode.Value}.");
    }

    /// <summary>Generates a unique temporary database name for staging a restore before atomic swap.</summary>
    public static string NextStagingName(IReadOnlySet<string> existingNames)
    {
        ArgumentNullException.ThrowIfNull(existingNames);

        for (var attempt = 0; attempt < 10; attempt++)
        {
            var candidate = DatasetPrefix + "tmp_" + RandomPart(8);
            if (!existingNames.Contains(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("Could not generate a unique staging database name.");
    }

    /// <summary>True when <paramref name="name"/> is a safe PostgreSQL identifier produced by this class.</summary>
    public static bool IsValidDatasetDatabaseName(string name) =>
        name.StartsWith(DatasetPrefix, StringComparison.Ordinal)
        && name.Length <= 63
        && name.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_');

    private static string RandomPart(int length) =>
        string.Create(length, 0, static (span, _) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                span[i] = RandomAlphabet[RandomNumberGenerator.GetInt32(RandomAlphabet.Length)];
            }
        });
}
