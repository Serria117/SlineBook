namespace SlineBook.Domain.Common;

/// <summary>Reads a whole amount in Vietnamese words ("số tiền bằng chữ").</summary>
public static class VietnameseNumberWords
{
    private static readonly string[] Digits = ["không", "một", "hai", "ba", "bốn", "năm", "sáu", "bảy", "tám", "chín"];

    /// <summary>The amount rounded to a whole number, with a capital first letter: 20800000 → "Hai mươi triệu tám trăm nghìn".</summary>
    public static string Read(decimal amount)
    {
        var value = Math.Round(amount, 0, MidpointRounding.AwayFromZero);
        var words = value == 0m ? Digits[0] : ReadPositive(Math.Abs(value), false);
        if (value < 0m)
        {
            words = "âm " + words;
        }

        return char.ToUpperInvariant(words[0]) + words[1..];
    }

    // "full" means a higher group exists, so zero hundreds are read ("không trăm linh năm").
    private static string ReadPositive(decimal value, bool full)
    {
        const decimal billion = 1_000_000_000m;
        if (value >= billion)
        {
            var rest = value % billion;
            var high = ReadPositive(decimal.Truncate(value / billion), full) + " tỷ";
            return rest == 0m ? high : $"{high} {ReadPositive(rest, true)}";
        }

        var number = (int)value;
        var parts = new List<string>(3);
        foreach (var (unit, name) in new[] { (1_000_000, " triệu"), (1_000, " nghìn"), (1, string.Empty) })
        {
            var group = number / unit % 1000;
            if (group != 0)
            {
                parts.Add(ReadGroup(group, full || parts.Count > 0) + name);
            }
        }

        return string.Join(' ', parts);
    }

    private static string ReadGroup(int group, bool full)
    {
        var (hundreds, tens, ones) = (group / 100, group / 10 % 10, group % 10);
        var parts = new List<string>(4);
        if (hundreds != 0 || full)
        {
            parts.Add(Digits[hundreds] + " trăm");
        }

        if (tens == 1)
        {
            parts.Add("mười");
        }
        else if (tens > 1)
        {
            parts.Add(Digits[tens] + " mươi");
        }
        else if (ones != 0 && parts.Count > 0)
        {
            parts.Add("linh");
        }

        if (ones != 0)
        {
            parts.Add((ones, tens) switch
            {
                (1, > 1) => "mốt",
                (5, > 0) => "lăm",
                _ => Digits[ones],
            });
        }

        return string.Join(' ', parts);
    }
}
