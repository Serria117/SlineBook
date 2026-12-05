using SlineBook.Regimes.Format;

namespace SlineBook.Infrastructure.Regimes;

/// <summary>Writes packages as <c>{code}.json</c> (lower case), the files embedded by SlineBook.Regimes.</summary>
public static class RegimePackageFiles
{
    /// <summary>Version of the packages generated from the v2 workbook (first delivery).</summary>
    public const string DefaultVersion = "2026.1";

    public static string FileName(RegimePackage package) => $"{package.Code.ToLowerInvariant()}.json";

    public static IReadOnlyList<string> Write(IEnumerable<RegimePackage> packages, string directory)
    {
        Directory.CreateDirectory(directory);
        var written = new List<string>();
        foreach (var package in packages)
        {
            var errors = RegimePackageSerializer.Validate(package);
            if (errors.Count > 0)
            {
                throw new InvalidDataException($"Package {package.Code} is invalid: {string.Join("; ", errors)}");
            }

            var path = Path.Combine(directory, FileName(package));
            File.WriteAllText(path, RegimePackageSerializer.Serialize(package), new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            written.Add(path);
        }

        return written;
    }
}
