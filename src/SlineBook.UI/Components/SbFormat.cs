using System.Globalization;

namespace SlineBook.UI.Components;

/// <summary>
/// Display and input formats (global rule 11): Vietnamese numbers (<c>1.039.309,25</c>) and dates (<c>dd/MM/yyyy</c>),
/// always with the vi-VN culture, never the machine's current culture.
/// </summary>
public static class SbFormat
{
    public const string DatePattern = "dd/MM/yyyy";

    public static CultureInfo Culture { get; } = CultureInfo.GetCultureInfo("vi-VN");

    public static string Money(decimal? value) => value?.ToString("N0", Culture) ?? string.Empty;

    /// <summary>Whole number with thousands separators (counts, quantities).</summary>
    public static string Count(long value) => value.ToString("N0", Culture);

    /// <summary>Number with up to <paramref name="decimals"/> decimal digits (no forced trailing zeros).</summary>
    public static string Number(decimal? value, int decimals = 0)
    {
        if (value is null)
        {
            return string.Empty;
        }

        var format = decimals <= 0 ? "#,##0" : "#,##0." + new string('#', decimals);
        return value.Value.ToString(format, Culture);
    }

    /// <summary>Parses text typed in the Vietnamese format; empty text is "no value" (true, null).</summary>
    public static bool TryParseNumber(string? text, out decimal? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (decimal.TryParse(text.Trim(), NumberStyles.Number, Culture, out var parsed))
        {
            value = parsed;
            return true;
        }

        return false;
    }

    public static string Date(DateOnly? value) => value?.ToString(DatePattern, Culture) ?? string.Empty;

    public static string DateTime(DateTimeOffset value) => value.ToLocalTime().ToString(DatePattern + " HH:mm", Culture);

    public static bool TryParseDate(string? text, out DateOnly value) =>
        DateOnly.TryParseExact(text?.Trim(), DatePattern, Culture, DateTimeStyles.None, out value);
}
