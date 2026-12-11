namespace SlineBook.Application.Portal;

/// <summary>One list request that the portal counts separately, so it needs its own CAPTCHA.</summary>
public sealed record PortalListScope(PortalInvoiceSubsystem Subsystem, int? ResultFilter);

/// <summary>
/// Which lists one run takes. The tax portal counts the cash-register list separately and it is the one that gets
/// overloaded, so it can be left out and the rest still runs (ADR-062).
/// </summary>
public enum PortalListGroups
{
    /// <summary>Everything: coded, code-less and cash-register lists.</summary>
    All = 0,

    /// <summary>Ordinary e-invoices only: groups 5 and 6 on purchases, the plain list on sales. No cash register.</summary>
    Standard = 1,

    /// <summary>Only the cash-register list (the <c>sco-query</c> subsystem), in both directions.</summary>
    CashRegister = 2,

    /// <summary>Only the purchase list the authority gave a code to (group 5); sales have no such list.</summary>
    Coded = 3,

    /// <summary>Only the purchase list of code-less invoices the authority accepted (group 6); sales have none.</summary>
    CodeLess = 4,
}

/// <summary>
/// The list requests one direction needs. The portal's purchase list refuses to search without a "kết quả kiểm tra"
/// group (<c>ttxly</c>), and each group is a separate run with a fresh CAPTCHA; sales and cash-register invoices do
/// not take a group. Recorded from SlineEtax, which works against the real portal (ADR-062).
/// </summary>
public static class PortalQueryScope
{
    /// <summary>The tax authority gave the invoice a code.</summary>
    public const int Coded = 5;

    /// <summary>The tax authority accepted a code-less invoice.</summary>
    public const int CodeLessAccepted = 6;

    /// <summary>An invoice started at a cash register (máy tính tiền); its list is the <c>sco-query</c> subsystem.</summary>
    public const int StartedAtCashRegister = 8;

    public static IReadOnlyList<PortalListScope> For(
        PortalInvoiceDirection direction,
        PortalListGroups groups = PortalListGroups.All)
    {
        var scopes = new List<PortalListScope>();

        if (direction == PortalInvoiceDirection.Purchase)
        {
            if (groups is PortalListGroups.All or PortalListGroups.Standard or PortalListGroups.Coded)
            {
                scopes.Add(new(PortalInvoiceSubsystem.Standard, Coded));
            }

            if (groups is PortalListGroups.All or PortalListGroups.Standard or PortalListGroups.CodeLess)
            {
                scopes.Add(new(PortalInvoiceSubsystem.Standard, CodeLessAccepted));
            }
        }
        else if (groups is PortalListGroups.All or PortalListGroups.Standard)
        {
            scopes.Add(new(PortalInvoiceSubsystem.Standard, null));
        }

        if (groups is PortalListGroups.All or PortalListGroups.CashRegister)
        {
            scopes.Add(new(PortalInvoiceSubsystem.Pos, null));
        }

        return scopes;
    }
}
