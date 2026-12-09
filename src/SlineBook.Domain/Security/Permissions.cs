namespace SlineBook.Domain.Security;

/// <summary>
/// Action-based permission codes (brief §7.5). Checked in the Application layer, not only by hiding buttons.
/// New modules add their own codes here and to <see cref="All"/>.
/// </summary>
public static class Permissions
{
    public const string PartnerView = "Partner.View";
    public const string PartnerCreate = "Partner.Create";
    public const string PartnerUpdate = "Partner.Update";
    public const string PartnerDeactivate = "Partner.Deactivate";
    public const string PartnerDelete = "Partner.Delete";
    public const string PartnerImport = "Partner.Import";
    public const string PartnerExport = "Partner.Export";
    public const string PartnerGroupManage = "PartnerGroup.Manage";

    public const string AccountView = "Account.View";
    public const string AccountManage = "Account.Manage";
    public const string PolicyChange = "Policy.Change";

    public const string CatalogView = "Catalog.View";
    public const string CatalogManage = "Catalog.Manage";

    public const string VoucherView = "Voucher.View";
    public const string VoucherCreate = "Voucher.Create";
    public const string VoucherUpdate = "Voucher.Update";
    public const string VoucherPost = "Voucher.Post";
    public const string VoucherUnpost = "Voucher.Unpost";
    public const string VoucherDelete = "Voucher.Delete";
    public const string SettlementManage = "Settlement.Manage";
    public const string OpeningManage = "Opening.Manage";
    public const string BankAccountView = "BankAccount.View";
    public const string BankAccountManage = "BankAccount.Manage";

    public const string DatasetCreate = "Dataset.Create";
    public const string DatasetUpgrade = "Dataset.Upgrade";
    public const string PeriodLock = "Period.Lock";
    public const string PeriodUnlock = "Period.Unlock";
    public const string UserManage = "User.Manage";

    public static IReadOnlyList<string> All { get; } =
    [
        PartnerView, PartnerCreate, PartnerUpdate, PartnerDeactivate, PartnerDelete,
        PartnerImport, PartnerExport, PartnerGroupManage,
        AccountView, AccountManage, PolicyChange,
        CatalogView, CatalogManage,
        VoucherView, VoucherCreate, VoucherUpdate, VoucherPost, VoucherUnpost, VoucherDelete,
        SettlementManage, OpeningManage, BankAccountView, BankAccountManage,
        DatasetCreate, DatasetUpgrade, PeriodLock, PeriodUnlock, UserManage,
    ];
}
