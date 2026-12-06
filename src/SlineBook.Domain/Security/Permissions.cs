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

    public const string DatasetCreate = "Dataset.Create";
    public const string DatasetUpgrade = "Dataset.Upgrade";
    public const string PeriodUnlock = "Period.Unlock";
    public const string UserManage = "User.Manage";

    public static IReadOnlyList<string> All { get; } =
    [
        PartnerView, PartnerCreate, PartnerUpdate, PartnerDeactivate, PartnerDelete,
        PartnerImport, PartnerExport, PartnerGroupManage,
        AccountView, AccountManage, PolicyChange,
        CatalogView, CatalogManage,
        DatasetCreate, DatasetUpgrade, PeriodUnlock, UserManage,
    ];
}
