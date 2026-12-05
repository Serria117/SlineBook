using SlineBook.Domain.Partners;
using SlineBook.Domain.Policies;
using SlineBook.Domain.Security;
using SlineBook.UI.Pages;

namespace SlineBook.UI.Shell;

/// <summary>
/// Modules of the first delivery (sidebar order of mockup 02). Every business module except "Tổng quan" opens the
/// "Đang phát triển" screen for now; P3/P4 replace their root components (Danh mục, Hệ thống).
/// </summary>
public static class BuiltInModules
{
    public static IEnumerable<ModuleDefinition> All(bool includeDeveloperPages)
    {
        var order = 0;

        ModuleDefinition Pending(string id, string title, string icon, string group, string menu) =>
            new(id, title, icon, group, typeof(UnderConstruction), Parameters: new Dictionary<string, object?> { ["Title"] = title, ["Icon"] = icon })
            {
                Order = order++,
                MenuGroup = menu,
            };

        yield return new ModuleDefinition("dashboard", UiText.Dashboard, "home", string.Empty, typeof(Dashboard)) { Order = order++, MenuGroup = UiText.MenuBusiness };
        yield return Pending("cash", UiText.Cash, "cash", UiText.GroupBusiness, UiText.MenuBusiness) with { Keywords = ["111", "phiếu thu", "phiếu chi"] };
        yield return Pending("bank", UiText.Bank, "bank", UiText.GroupBusiness, UiText.MenuBusiness) with { Keywords = ["112", "ngân hàng", "ủy nhiệm chi"] };
        yield return Pending("purchase", UiText.Purchase, "cart", UiText.GroupBusiness, UiText.MenuBusiness) with { Keywords = ["331", "nhà cung cấp"] };
        yield return Pending("sales", UiText.Sales, "tag", UiText.GroupBusiness, UiText.MenuBusiness) with { Keywords = ["131", "khách hàng", "511"] };
        yield return Pending("einvoice", UiText.EInvoice, "inv", UiText.GroupBusiness, UiText.MenuBusiness) with { Keywords = ["hđđt", "hóa đơn"] };
        yield return Pending("inventory", UiText.Inventory, "box", UiText.GroupBusiness, UiText.MenuBusiness) with
        {
            Keywords = ["152", "156", "nhập kho", "xuất kho"],
            Sectors = BusinessSector.Trade | BusinessSector.Manufacturing | BusinessSector.Construction,
        };
        yield return Pending("tools", UiText.Tools, "tool", UiText.GroupBusiness, UiText.MenuBusiness) with { Keywords = ["ccdc", "153", "242"] };
        yield return Pending("fixed-assets", UiText.FixedAssets, "asset", UiText.GroupBusiness, UiText.MenuBusiness) with { Keywords = ["tscđ", "211", "214", "khấu hao"] };
        yield return Pending("payroll", UiText.Payroll, "pay", UiText.GroupBusiness, UiText.MenuBusiness) with { Keywords = ["334", "bảng lương"] };
        yield return Pending("tax", UiText.Tax, "tax", UiText.GroupBusiness, UiText.MenuBusiness) with { Keywords = ["333", "gtgt", "tndn", "tncn"] };
        yield return Pending("costing", UiText.Costing, "cost", UiText.GroupBusiness, UiText.MenuBusiness) with
        {
            Keywords = ["154", "giá thành", "công trình"],
            Sectors = BusinessSector.Manufacturing | BusinessSector.Construction,
        };
        yield return Pending("general-ledger", UiText.GeneralLedger, "sum", UiText.GroupBusiness, UiText.MenuBusiness) with { Keywords = ["khóa sổ", "kết chuyển"] };
        ModuleDefinition PartnerList(string id, string title, string icon, PartnerRoleType role, string[] keywords) =>
            new(id, title, icon, UiText.GroupCatalogs, typeof(PartnerList), Permissions.PartnerView, keywords,
                new Dictionary<string, object?> { [nameof(Pages.PartnerList.Role)] = role })
            {
                Order = order++,
                MenuGroup = UiText.MenuUtilities,
            };

        yield return PartnerList("customers", UiText.Customers, "users", PartnerRoleType.Customer, ["khách hàng", "kh", "131", "đối tượng", "danh mục"]);
        yield return PartnerList("suppliers", UiText.Suppliers, "truck", PartnerRoleType.Supplier, ["nhà cung cấp", "ncc", "331", "đối tượng", "danh mục"]);
        yield return PartnerList("employees", UiText.Employees, "idcard", PartnerRoleType.Employee, ["nhân viên", "nv", "đối tượng", "danh mục"]);
        yield return new ModuleDefinition("partner-groups", UiText.PartnerGroups, "folder", UiText.GroupCatalogs, typeof(PartnerGroups), Permissions.PartnerView)
        {
            Order = order++,
            MenuGroup = UiText.MenuUtilities,
            Keywords = ["nhóm khách hàng", "nhóm nhà cung cấp", "nhóm kh", "nhóm ncc", "danh mục"],
        };
        yield return Pending("reports", UiText.Reports, "rep", UiText.GroupReportsSystem, UiText.MenuReports) with { Keywords = ["bctc", "cân đối"] };
        yield return new ModuleDefinition("accounts", UiText.ChartOfAccounts, "sum", UiText.GroupReportsSystem, typeof(ChartOfAccounts), Permissions.AccountView)
        {
            Order = order++,
            MenuGroup = UiText.MenuUtilities,
            Keywords = ["tài khoản", "hệ thống tài khoản", "danh mục", "tk", "111", "131", "331"],
        };
        yield return new ModuleDefinition("options", UiText.Options, "gear", UiText.GroupReportsSystem, typeof(BusinessOptions), Permissions.AccountView)
        {
            Order = order++,
            MenuGroup = UiText.MenuUtilities,
            Keywords = ["tùy chọn", "thiết lập", "lĩnh vực", "giá xuất kho", "thuế gtgt", "khấu hao", "chính sách kế toán"],
        };
        yield return Pending("system", UiText.System, "gear", UiText.GroupReportsSystem, UiText.MenuUtilities) with { Keywords = ["chế độ kế toán", "người dùng", "phân quyền"] };

        if (includeDeveloperPages)
        {
            yield return new ModuleDefinition("ui-gallery", UiText.UiGallery, "list", UiText.GroupReportsSystem, typeof(UiGallery))
            {
                Order = order++,
                MenuGroup = UiText.MenuUtilities,
                Keywords = ["component", "datagrid"],
            };
        }
    }
}
