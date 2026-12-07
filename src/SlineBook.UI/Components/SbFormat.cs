using System.Globalization;

namespace SlineBook.UI.Components;

/// <summary>
/// Display and input formats (global rule 11): Vietnamese numbers (<c>1.039.309,25</c>) and dates (<c>dd/MM/yyyy</c>),
/// always with the vi-VN culture, never the machine's current culture.
/// </summary>
public static class SbFormat
{
    public const string DatePattern = "dd/MM/yyyy";
    public const int MinDateYear = 1900;
    public const int MaxDateYear = 2100;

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

    /// <summary>
    /// Validates date text typed in <c>dd/MM/yyyy</c> format.
    /// Returns a Vietnamese error message or <c>null</c> when valid (or still being typed when <paramref name="isCompleteCheck"/> is <c>false</c>).
    /// </summary>
    public static string? ValidateDateText(string? text, bool isCompleteCheck)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        foreach (var ch in text)
        {
            if ((ch < '0' || ch > '9') && ch != '/')
            {
                return SlineBook.UI.Pages.FormatTexts.DateInvalidChar;
            }
        }

        var parts = text.Split('/');
        if (parts.Length > 3)
        {
            return SlineBook.UI.Pages.FormatTexts.DateInvalid;
        }

        var day = 0;
        var hasDay = parts[0].Length == 2 && int.TryParse(parts[0], CultureInfo.InvariantCulture, out day);
        if (hasDay && (day < 1 || day > 31))
        {
            return SlineBook.UI.Pages.FormatTexts.DateInvalidDay;
        }

        var month = 0;
        var hasMonth = parts.Length >= 2 && parts[1].Length == 2 && int.TryParse(parts[1], CultureInfo.InvariantCulture, out month);
        if (hasMonth && (month < 1 || month > 12))
        {
            return SlineBook.UI.Pages.FormatTexts.DateInvalidMonth;
        }

        if (hasDay && hasMonth && day >= 1 && month is >= 1 and <= 12 && day > System.DateTime.DaysInMonth(2024, month))
        {
            return SlineBook.UI.Pages.FormatTexts.DateInvalid;
        }

        if (text.Length == 10)
        {
            if (!TryParseDate(text, out var parsed))
            {
                return SlineBook.UI.Pages.FormatTexts.DateInvalid;
            }

            if (parsed.Year < MinDateYear || parsed.Year > MaxDateYear)
            {
                return SlineBook.UI.Pages.FormatTexts.DateOutOfRange;
            }

            return null;
        }

        if (isCompleteCheck && text.Length > 0 && text.Length < 10)
        {
            return SlineBook.UI.Pages.FormatTexts.DateIncomplete;
        }

        return null;
    }
}
