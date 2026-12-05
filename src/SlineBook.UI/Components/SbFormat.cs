using System.Globalization;

namespace SlineBook.UI.Components;

/// <summary>Display formats: Vietnamese culture (1.234.567,89 and dd/MM/yyyy).</summary>
public static class SbFormat
{
    public static CultureInfo Culture { get; } = CultureInfo.GetCultureInfo("vi-VN");

    public static string Money(decimal? value) => value?.ToString("N0", Culture) ?? string.Empty;

    public static string Date(DateOnly? value) => value?.ToString("dd/MM/yyyy", Culture) ?? string.Empty;
}
