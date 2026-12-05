using System.Globalization;

namespace SlineBook.Application.Datasets;

/// <summary>Compares regime package versions such as "2026.1" (numeric parts, compared left to right).</summary>
public static class PackageVersions
{
    public static bool IsNewer(string candidate, string current) => Compare(candidate, current) > 0;

    public static int Compare(string a, string b)
    {
        var x = Parts(a);
        var y = Parts(b);
        for (var i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            var cmp = (i < x.Length ? x[i] : 0).CompareTo(i < y.Length ? y[i] : 0);
            if (cmp != 0)
            {
                return cmp;
            }
        }

        return 0;
    }

    private static int[] Parts(string version) =>
        (version ?? string.Empty).Split('.', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0)
            .ToArray();
}
