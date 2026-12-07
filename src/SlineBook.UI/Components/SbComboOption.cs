using SlineBook.Application.Banking;
using SlineBook.Application.Catalogs;
using SlineBook.Application.Opening;
using SlineBook.Application.Partners;
using SlineBook.Domain.Common;

namespace SlineBook.UI.Components;

public enum SbComboBadgeTone
{
    Neutral,
    Warning,
}

/// <summary>One item displayed in <see cref="SbComboBox"/> with pre-normalized search text.</summary>
public sealed record SbComboOption
{
    public SbComboOption(
        string value,
        string code,
        string name,
        string? displayText = null,
        string? meta = null,
        string? badge = null,
        SbComboBadgeTone badgeTone = SbComboBadgeTone.Neutral,
        bool disabled = false,
        string? extraSearch = null)
    {
        Value = value;
        Code = code;
        Name = name;
        DisplayText = displayText ?? $"{code} – {name}";
        Meta = meta;
        Badge = badge;
        BadgeTone = badgeTone;
        Disabled = disabled;
        NormalizedCode = SearchText.Normalize(code);
        SearchNormalized = SearchText.Normalize(string.Join(' ', code, name, meta ?? string.Empty, extraSearch ?? string.Empty));
    }

    public string Value { get; }

    public string Code { get; }

    public string Name { get; }

    public string DisplayText { get; }

    public string? Meta { get; }

    public string? Badge { get; }

    public SbComboBadgeTone BadgeTone { get; }

    public bool Disabled { get; }

    public string NormalizedCode { get; }

    public string SearchNormalized { get; }
}

/// <summary>Factory helpers mapping SlineBook DTOs into <see cref="SbComboOption"/> lists.</summary>
public static class SbComboOptions
{
    public static IReadOnlyList<SbComboOption> FromAccounts(
        OpeningOptions options,
        Func<OpeningAccountOption, bool>? predicate = null)
    {
        var source = options.AllAccounts ?? options.Accounts;
        var list = predicate is null ? source : source.Where(predicate);
        return list.Select(a =>
        {
            string? badge = null;
            var tone = SbComboBadgeTone.Neutral;
            if (!a.IsPostable)
            {
                badge = UiText.ComboNonLeafBadge;
            }
            else if (!a.IsSelectable && a.NeedsBankAccount)
            {
                badge = UiText.ComboUnboundBankBadge;
            }
            else if (a.NeedsPartner)
            {
                badge = UiText.ComboNeedsPartnerBadge;
                tone = SbComboBadgeTone.Warning;
            }

            return new SbComboOption(
                value: $"{a.Number} – {a.Name}",
                code: a.Number,
                name: a.Name,
                badge: badge,
                badgeTone: tone,
                disabled: !a.IsSelectable);
        }).ToList();
    }

    public static IReadOnlyList<SbComboOption> FromPartners(IEnumerable<OpeningPartnerOption> partners) =>
        partners.Select(p => new SbComboOption(
            value: $"{p.Code} – {p.Name}",
            code: p.Code,
            name: p.Name,
            meta: string.IsNullOrWhiteSpace(p.TaxCode) ? null : $"MST {p.TaxCode}",
            extraSearch: p.TaxCode)).ToList();

    public static IReadOnlyList<SbComboOption> FromAccountCodes(IEnumerable<LookupItem> accounts) =>
        accounts.Select(a => new SbComboOption(
            value: a.Code,
            code: a.Code,
            name: a.Name,
            displayText: $"{a.Code} – {a.Name}")).ToList();

    public static IReadOnlyList<SbComboOption> FromBanks(IEnumerable<BankDto> banks) =>
        banks.Select(b => new SbComboOption(
            value: b.ShortName,
            code: b.Code,
            name: b.ShortName,
            displayText: b.ShortName,
            meta: b.Name,
            extraSearch: b.Name)).ToList();

    public static IReadOnlyList<SbComboOption> FromBankGlLeaves(BankGlOptions options)
    {
        if (options.AllDeposits is { Count: > 0 } deposits)
        {
            return deposits.Select(d =>
            {
                string? badge = d.IsParent
                    ? UiText.ComboNonLeafBadge
                    : d.IsBoundToOther
                        ? UiText.ComboBoundBankBadge
                        : null;
                return new SbComboOption(
                    value: $"{d.Number} – {d.Name}",
                    code: d.Number,
                    name: d.Name,
                    badge: badge,
                    disabled: d.IsParent || d.IsBoundToOther);
            }).ToList();
        }

        return options.Leaves.Select(o => new SbComboOption($"{o.Number} – {o.Name}", o.Number, o.Name)).ToList();
    }

    public static IReadOnlyList<SbComboOption> FromBankGlParents(BankGlOptions options)
    {
        if (options.AllDeposits is { Count: > 0 } deposits)
        {
            return deposits.Select(d =>
            {
                string? badge = d.IsBound
                    ? UiText.ComboBoundBankBadge
                    : d.HasEntries
                        ? UiText.ComboHasEntriesBadge
                        : null;
                return new SbComboOption(
                    value: $"{d.Number} – {d.Name}",
                    code: d.Number,
                    name: d.Name,
                    badge: badge,
                    disabled: d.IsBound || d.HasEntries);
            }).ToList();
        }

        return options.Parents.Select(o => new SbComboOption($"{o.Number} – {o.Name}", o.Number, o.Name)).ToList();
    }
}
