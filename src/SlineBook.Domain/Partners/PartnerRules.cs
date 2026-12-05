using System.Net.Mail;
using SlineBook.Domain.Common;

namespace SlineBook.Domain.Partners;

/// <summary>Shared text checks of the partner catalog.</summary>
internal static class PartnerRules
{
    public static string Required(string? value, int maxLength, string code, string message)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            throw new DomainException(code, message);
        }

        return trimmed.Length > maxLength
            ? throw new DomainException(code, $"{message} (tối đa {maxLength} ký tự)")
            : trimmed;
    }

    public static string? Optional(string? value, int maxLength, string field)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length > maxLength
            ? throw new DomainException("partner.too_long", $"{field} dài quá {maxLength} ký tự.")
            : trimmed;
    }

    public static string? Email(string? value, string field)
    {
        var email = Optional(value, 200, field);
        if (email is null)
        {
            return null;
        }

        // Several addresses may be separated by ';' or ',' (e-invoice e-mails often go to more than one person).
        foreach (var part in email.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!MailAddress.TryCreate(part, out var parsed) || parsed.Address != part)
            {
                throw new DomainException("partner.email_invalid", $"{field} không hợp lệ: {part}");
            }
        }

        return email;
    }

    public static int? Days(int? value)
    {
        if (value is < 0 or > 3650)
        {
            throw new DomainException("partner.term_invalid", "Hạn nợ phải từ 0 đến 3650 ngày.");
        }

        return value;
    }

    public static decimal? Money(decimal? value)
    {
        if (value is < 0)
        {
            throw new DomainException("partner.limit_invalid", "Hạn mức nợ không được âm.");
        }

        return value is null ? null : decimal.Round(value.Value, 2);
    }
}
