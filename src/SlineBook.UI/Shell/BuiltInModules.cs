using SlineBook.Domain.Partners;
using SlineBook.Domain.Policies;
using SlineBook.Domain.Security;
using SlineBook.Domain.EInvoices;
using SlineBook.Domain.Vouchers;
using SlineBook.UI.Pages;

namespace SlineBook.UI.Shell;

/// <summary>
/// Modules of the first delivery (sidebar order of mockup 02). Every business module except "Tổng quan" opens the
/// "Đang phát triển" screen for now; P3/P4 replace their root components (Danh mục, Hệ thống).
/// </summary>
public static class BuiltInModules
{
    /// <summary>
    /// Sidebar top level in display order (NavigationRedesign mockup: 26 flat entries → 10). Each entry is a workspace
    /// whose sub-tabs are the modules naming it as <see cref="ModuleDefinition.ParentId"/>; every other module keeps
    /// its id and stays reachable through Ctrl+K, the menu bar and the catalog hub.
    /// </summary>
    private static readonly string[] SidebarOrder =
    [
        "dashboard", "cash", "bank", "general-ledger", "purchase", "sales", "einvoice-admin", "inventory",
        "tools", "fixed-assets", "payroll", "tax", "costing",
        "reports", "catalogs", "setup",
    ];

    private static readonly string[] ExtensionModules = ["tools", "fixed-assets", "payroll", "tax", "costing"];

    private static readonly Dictionary<string, string> ParentOf = new()
    {
        ["cash-receipts"] = "cash",
        ["cash-payments"] = "cash",
        ["bank-credits"] = "bank",
        ["bank-debits"] = "bank",
        ["bank-statements"] = "bank",
        ["general-vouchers"] = "general-ledger",
        ["vat-closing"] = "general-ledger",
        ["profit-closing"] = "general-ledger",
        ["period-lock"] = "general-ledger",
        ["purchase-invoices"] = "purchase",
        ["purchase-einvoices"] = "purchase",
        ["sales-einvoices"] = "sales",
        ["einvoice-runs"] = "einvoice-admin",
        ["einvoice-pending"] = "einvoice-admin",
        ["einvoice-memory"] = "purchase",
        ["sales-invoices"] = "sales",
        ["purchase-adjustments"] = "purchase",
        ["sales-adjustments"] = "sales",
        ["settlement"] = "general-ledger",
        ["offset-vouchers"] = "general-ledger",
        ["stock-receipts"] = "inventory",
        ["stock-issues"] = "inventory",
        ["stock-transfers"] = "inventory",
        ["stock-report"] = "inventory",
        ["opening-stock"] = "inventory",
        ["einvoice"] = "sales",
        ["account-ledger"] = "reports",
        ["vat-purchases"] = "reports",
        ["vat-sales"] = "reports",
        ["debt-aging"] = "reports",
        ["debt-summary"] = "reports",
        ["opening-balances"] = "setup",
        ["options"] = "setup",
        ["account-rules"] = "setup",
        ["ui-gallery"] = "setup",
    };

    public static IEnumerable<ModuleDefinition> All(bool includeDeveloperPages)
    {
        var defined = Define(includeDeveloperPages).ToList();
        var setupOrder = defined.Count;
        defined.Add(new ModuleDefinition("setup", UiText.SetupWorkspace, "gear", string.Empty, typeof(ModuleWorkspace),
            Parameters: new Dictionary<string, object?> { ["WorkspaceId"] = "setup" })
        {
            Order = setupOrder,
            MenuGroup = UiText.MenuUtilities,
            Keywords = ["thiết lập", "đầu kỳ", "số dư đầu kỳ", "tùy chọn", "hệ thống"],
        });

        var parents = ParentOf.Values.ToHashSet();
        foreach (var module in defined)
        {
            var id = module.Id;
            var sidebarIndex = Array.IndexOf(SidebarOrder, id);
            var result = module;

            if (ParentOf.TryGetValue(id, out var parent))
            {
                result = result with { ParentId = parent, ShowInSidebar = false };
            }
            else if (sidebarIndex < 0)
            {
                result = result with { ShowInSidebar = false };
            }

            if (sidebarIndex >= 0)
            {
                result = result with { Group = GroupOf(id) };
                if (parents.Contains(id))
                {
                    result = result with
                    {
                        RootComponent = typeof(ModuleWorkspace),
                        Parameters = new Dictionary<string, object?> { ["WorkspaceId"] = id },
                    };
                }

                if (id == "setup")
                {
                    result = result with { PinToBottom = true };
                }
            }

            yield return result with { Order = sidebarIndex >= 0 ? sidebarIndex : 1000 + module.Order };
        }
    }

    private static string GroupOf(string id) => id switch
    {
        "dashboard" or "setup" => string.Empty,
        "reports" or "catalogs" => UiText.GroupReportsCatalogs,
        _ when ExtensionModules.Contains(id) => UiText.GroupExtensions,
        _ => UiText.GroupBusiness,
    };

    private static IEnumerable<ModuleDefinition> Define(bool includeDeveloperPages)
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
        yield return Pending("general-ledger", UiText.GeneralLedger, "sum", UiText.GroupBusiness, UiText.MenuBusiness) with { Keywords = ["khóa sổ", "kết chuyển", "công nợ", "131", "331"] };
        ModuleDefinition PartnerList(string id, string title, string icon, PartnerRoleType role, string[] keywords) =>
            new(id, title, icon, UiText.GroupCatalogs, typeof(PartnerList), Permissions.PartnerView, keywords,
                new Dictionary<string, object?> { [nameof(Pages.PartnerList.Role)] = role })
            {
                Order = order++,
                MenuGroup = UiText.MenuUtilities,
                ShowInSidebar = false,
                ShowInMenu = false,
            };

        ModuleDefinition GenericCatalog(string id, string catalogType, string title, string icon, string[] keywords, BusinessSector sectors = BusinessSector.None) =>
            new(id, title, icon, UiText.GroupCatalogs, typeof(GenericCatalogPage), Permissions.CatalogView, keywords,
                new Dictionary<string, object?>
                {
                    [nameof(GenericCatalogPage.CatalogType)] = catalogType,
                    [nameof(GenericCatalogPage.Title)] = title,
                })
            {
                Order = order++,
                MenuGroup = UiText.MenuUtilities,
                ShowInSidebar = false,
                ShowInMenu = false,
                Sectors = sectors,
            };

        yield return PartnerList("customers", UiText.Customers, "users", PartnerRoleType.Customer, ["khách hàng", "kh", "131", "đối tượng", "danh mục"]);
        yield return PartnerList("suppliers", UiText.Suppliers, "truck", PartnerRoleType.Supplier, ["nhà cung cấp", "ncc", "331", "đối tượng", "danh mục"]);
        yield return PartnerList("employees", UiText.Employees, "idcard", PartnerRoleType.Employee, ["nhân viên", "nv", "đối tượng", "danh mục"]);
        yield return new ModuleDefinition("partner-groups", UiText.PartnerGroups, "folder", UiText.GroupCatalogs, typeof(PartnerGroups), Permissions.PartnerView)
        {
            Order = order++,
            MenuGroup = UiText.MenuUtilities,
            ShowInSidebar = false,
            ShowInMenu = false,
            Keywords = ["nhóm khách hàng", "nhóm nhà cung cấp", "nhóm kh", "nhóm ncc", "danh mục"],
        };
        yield return Pending("reports", UiText.Reports, "rep", UiText.GroupReportsSystem, UiText.MenuReports) with { Keywords = ["bctc", "cân đối"] };
        yield return new ModuleDefinition("catalogs", UiText.Catalogs, "list", UiText.GroupReportsSystem, typeof(CatalogHub))
        {
            Order = order++,
            MenuGroup = UiText.MenuUtilities,
            Keywords = ["danh mục", "khách hàng", "nhà cung cấp", "tài khoản", "vật tư", "kho"],
        };
        yield return new ModuleDefinition("accounts", UiText.ChartOfAccounts, "sum", UiText.GroupCatalogs, typeof(ChartOfAccounts), Permissions.AccountView)
        {
            Order = order++,
            MenuGroup = UiText.MenuUtilities,
            ShowInSidebar = false,
            ShowInMenu = false,
            Keywords = ["tài khoản", "hệ thống tài khoản", "danh mục", "tk", "111", "131", "331"],
        };
        foreach (var (id, type, icon, keywords) in new (string, VoucherType, string, string[])[]
        {
            ("cash-receipts", VoucherType.CashReceipt, "cash", ["phiếu thu", "thu tiền mặt", "pt", "111"]),
            ("cash-payments", VoucherType.CashPayment, "cash", ["phiếu chi", "chi tiền mặt", "pc", "111"]),
            ("bank-credits", VoucherType.BankCredit, "bank", ["báo có", "thu tiền gửi", "bc", "112"]),
            ("bank-debits", VoucherType.BankDebit, "bank", ["báo nợ", "chi tiền gửi", "chuyển khoản", "bn", "112"]),
        })
        {
            yield return new ModuleDefinition(id, VoucherPageTexts.TypeName(type), icon, UiText.GroupBusiness, typeof(VoucherList), Permissions.VoucherView, keywords,
                new Dictionary<string, object?> { [nameof(VoucherList.Type)] = type, [nameof(VoucherList.Title)] = VoucherPageTexts.TypeName(type) })
            {
                Order = order++,
                MenuGroup = UiText.MenuBusiness,
            };
        }

        yield return new ModuleDefinition("bank-statements", BankStatementPageTexts.Title, "bank", UiText.GroupBusiness, typeof(BankStatementsPage), Permissions.VoucherView,
            ["sao kê", "sổ phụ", "nhập sao kê", "112", "ngân hàng"])
        {
            Order = order++,
            MenuGroup = UiText.MenuBusiness,
        };
        yield return new ModuleDefinition("purchase-invoices", VoucherPageTexts.TypeName(VoucherType.PurchaseInvoice), "cart", UiText.GroupBusiness, typeof(VoucherList), Permissions.VoucherView,
            ["chứng từ mua hàng", "hóa đơn mua", "mua hàng", "mua dịch vụ", "331", "133", "nhà cung cấp", "mh"],
            new Dictionary<string, object?> { [nameof(VoucherList.Type)] = VoucherType.PurchaseInvoice, [nameof(VoucherList.Title)] = VoucherPageTexts.TypeName(VoucherType.PurchaseInvoice) })
        {
            Order = order++,
            MenuGroup = UiText.MenuBusiness,
        };
        yield return new ModuleDefinition("purchase-einvoices", EInvoicePageTexts.Title, "list", UiText.GroupBusiness, typeof(EInvoiceInbox), Permissions.VoucherView,
            ["hóa đơn điện tử", "hộp thư hóa đơn", "hóa đơn mua vào", "nhập xml", "hóa đơn đầu vào", "zip"])
        {
            Order = order++,
            MenuGroup = UiText.MenuBusiness,
        };
        yield return new ModuleDefinition("einvoice-memory", EInvoiceMemoryTexts.Title, "list", UiText.GroupBusiness, typeof(EInvoiceMemoryPage), Permissions.VoucherView,
            ["ghi nhớ khớp hàng", "khớp hóa đơn"])
        {
            Order = order++,
            MenuGroup = UiText.MenuBusiness,
        };
        yield return new ModuleDefinition("sales-invoices", VoucherPageTexts.TypeName(VoucherType.SalesInvoice), "tag", UiText.GroupBusiness, typeof(VoucherList), Permissions.VoucherView,
            ["hóa đơn bán", "bán hàng", "bán dịch vụ", "131", "3331", "khách hàng", "bh"],
            new Dictionary<string, object?> { [nameof(VoucherList.Type)] = VoucherType.SalesInvoice, [nameof(VoucherList.Title)] = VoucherPageTexts.TypeName(VoucherType.SalesInvoice) })
        {
            Order = order++,
            MenuGroup = UiText.MenuBusiness,
        };
        yield return new ModuleDefinition("sales-einvoices", EInvoicePageTexts.PageTitle(EInvoiceDirection.Sale), "list", UiText.GroupBusiness, typeof(EInvoiceInbox), Permissions.VoucherView,
            ["hóa đơn điện tử bán ra", "nhập xml bán", "hóa đơn đầu ra"],
            new Dictionary<string, object?> { [nameof(EInvoiceInbox.Direction)] = EInvoiceDirection.Sale })
        {
            Order = order++,
            MenuGroup = UiText.MenuBusiness,
        };

        foreach (var (id, type, keywords) in new (string, VoucherType, string[])[]
        {
            ("purchase-adjustments", VoucherType.PurchaseAdjustment, ["trả lại hàng mua", "giảm giá mua", "chiết khấu thương mại", "gm"]),
            ("sales-adjustments", VoucherType.SalesAdjustment, ["giảm trừ doanh thu", "hàng bán trả lại", "chiết khấu thương mại", "521", "gb"]),
        })
        {
            yield return new ModuleDefinition(id, VoucherPageTexts.TypeName(type), "list", UiText.GroupBusiness, typeof(VoucherList), Permissions.VoucherView, keywords,
                new Dictionary<string, object?> { [nameof(VoucherList.Type)] = type, [nameof(VoucherList.Title)] = VoucherPageTexts.TypeName(type) })
            {
                Order = order++,
                MenuGroup = UiText.MenuBusiness,
            };
        }

        foreach (var (id, direction, title) in new[]
        {
            ("vat-purchases", VatDirection.Input, ReportPageTexts.PurchaseListing),
            ("vat-sales", VatDirection.Output, ReportPageTexts.SalesListing),
        })
        {
            yield return new ModuleDefinition(id, title, "list", UiText.GroupBusiness, typeof(VatListingPage), Permissions.VoucherView,
                ["bảng kê", "gtgt", "vat", "thuế"], new Dictionary<string, object?> { [nameof(VatListingPage.Direction)] = direction })
            {
                Order = order++,
                MenuGroup = UiText.MenuBusiness,
            };
        }

        yield return new ModuleDefinition("debt-aging", ReportPageTexts.Aging, "sum", UiText.GroupBusiness, typeof(DebtAgingPage), Permissions.VoucherView,
            ["tuổi nợ", "quá hạn", "131", "331"])
        {
            Order = order++,
            MenuGroup = UiText.MenuBusiness,
        };
        yield return new ModuleDefinition("debt-summary", ReportPageTexts.Summary, "sum", UiText.GroupBusiness, typeof(DebtSummaryPage), Permissions.VoucherView,
            ["đối chiếu công nợ", "tổng hợp công nợ", "131", "331"])
        {
            Order = order++,
            MenuGroup = UiText.MenuBusiness,
        };
        yield return new ModuleDefinition("offset-vouchers", VoucherPageTexts.TypeName(VoucherType.Offset), "sum", UiText.GroupBusiness, typeof(VoucherList), Permissions.VoucherView,
            ["bù trừ công nợ", "đối trừ", "131", "331", "bt"],
            new Dictionary<string, object?> { [nameof(VoucherList.Type)] = VoucherType.Offset, [nameof(VoucherList.Title)] = VoucherPageTexts.TypeName(VoucherType.Offset) })
        {
            Order = order++,
            MenuGroup = UiText.MenuBusiness,
        };
        foreach (var (id, type, keywords) in new (string, VoucherType, string[])[]
        {
            ("stock-receipts", VoucherType.StockReceipt, ["phiếu nhập kho", "nhập kho khác", "nhập thừa", "kiểm kê", "pnk", "152", "156", "kho"]),
            ("stock-issues", VoucherType.StockIssue, ["phiếu xuất kho", "xuất kho khác", "xuất dùng", "xuất thiếu", "kiểm kê", "pxk", "152", "156", "kho"]),
            ("stock-transfers", VoucherType.StockTransfer, ["phiếu chuyển kho", "chuyển kho", "điều chuyển", "pck", "kho"]),
        })
        {
            yield return new ModuleDefinition(id, VoucherPageTexts.TypeName(type), "box", UiText.GroupBusiness, typeof(VoucherList), Permissions.VoucherView,
                keywords, new Dictionary<string, object?> { [nameof(VoucherList.Type)] = type, [nameof(VoucherList.Title)] = VoucherPageTexts.TypeName(type) })
            {
                Order = order++,
                MenuGroup = UiText.MenuBusiness,
                Sectors = BusinessSector.Trade | BusinessSector.Manufacturing | BusinessSector.Construction,
            };
        }

        yield return new ModuleDefinition("general-vouchers", VoucherPageTexts.TypeName(VoucherType.General), "list", UiText.GroupBusiness, typeof(VoucherList), Permissions.VoucherView,
            ["chứng từ nghiệp vụ khác", "bút toán", "nk", "định khoản"],
            new Dictionary<string, object?> { [nameof(VoucherList.Type)] = VoucherType.General, [nameof(VoucherList.Title)] = VoucherPageTexts.TypeName(VoucherType.General) })
        {
            Order = order++,
            MenuGroup = UiText.MenuBusiness,
        };
        yield return new ModuleDefinition("settlement", SettlementPageTexts.Title, "sum", UiText.GroupBusiness, typeof(SettlementPage), Permissions.VoucherView,
            ["gạch nợ", "công nợ", "đối trừ", "131", "331", "fifo"])
        {
            Order = order++,
            MenuGroup = UiText.MenuBusiness,
        };
        yield return new ModuleDefinition("vat-closing", VatClosingPageTexts.Title, "sum", UiText.GroupBusiness, typeof(VatClosingPage), Permissions.VoucherView,
            ["kết chuyển thuế", "gtgt", "vat", "33311", "1331"])
        {
            Order = order++,
            MenuGroup = UiText.MenuBusiness,
        };
        yield return new ModuleDefinition("profit-closing", ProfitClosingPageTexts.Title, "sum", UiText.GroupBusiness, typeof(ProfitClosingPage), Permissions.VoucherView,
            ["kết chuyển", "lãi lỗ", "911", "4212", "4211"])
        {
            Order = order++,
            MenuGroup = UiText.MenuBusiness,
        };
        yield return new ModuleDefinition("period-lock", PeriodLockPageTexts.Title, "sum", UiText.GroupBusiness, typeof(PeriodLockPage), Permissions.VoucherView,
            ["khóa sổ", "mở khóa", "ngày khóa sổ"])
        {
            Order = order++,
            MenuGroup = UiText.MenuBusiness,
        };
        yield return Pending("einvoice", UiText.EInvoice, "inv", UiText.GroupBusiness, UiText.MenuBusiness) with { Keywords = ["hđđt", "hóa đơn"] };
        yield return new ModuleDefinition("account-ledger", LedgerPageTexts.Title, "rep", UiText.GroupReportsSystem, typeof(AccountLedgerPage), Permissions.VoucherView,
            ["sổ chi tiết", "sổ quỹ", "sổ tiền gửi", "sổ công nợ", "111", "112", "131", "331"])
        {
            Order = order++,
            MenuGroup = UiText.MenuReports,
        };
        yield return new ModuleDefinition("trial-balance", TrialBalancePageTexts.Title, "rep", UiText.GroupReportsSystem, typeof(TrialBalancePage), Permissions.VoucherView,
            ["cân đối", "số phát sinh", "cđps"])
        {
            Order = order++,
            MenuGroup = UiText.MenuReports,
        };
        yield return new ModuleDefinition("stock-report", StockPageTexts.ReportTitle, "rep", UiText.GroupReportsSystem, typeof(StockReportPage), Permissions.VoucherView,
            ["nhập xuất tồn", "thẻ kho", "tồn kho", "giá xuất kho", "kho"])
        {
            Order = order++,
            MenuGroup = UiText.MenuReports,
            Sectors = BusinessSector.Trade | BusinessSector.Manufacturing | BusinessSector.Construction,
        };
        yield return new ModuleDefinition("opening-stock", StockPageTexts.OpeningTitle, "box", UiText.GroupReportsSystem, typeof(OpeningStockPage), Permissions.VoucherView,
            ["tồn đầu kỳ", "tồn kho", "kho"])
        {
            Order = order++,
            MenuGroup = UiText.MenuUtilities,
            Sectors = BusinessSector.Trade | BusinessSector.Manufacturing | BusinessSector.Construction,
        };
        yield return new ModuleDefinition("opening-balances", OpeningPageTexts.Title, "sum", UiText.GroupReportsSystem, typeof(OpeningBalances), Permissions.VoucherView)
        {
            Order = order++,
            MenuGroup = UiText.MenuUtilities,
            Keywords = ["số dư đầu kỳ", "đầu kỳ", "công nợ đầu kỳ", "tồn quỹ", "dk"],
        };
        yield return new ModuleDefinition("options", UiText.Options, "gear", UiText.GroupReportsSystem, typeof(BusinessOptions), Permissions.AccountView)
        {
            Order = order++,
            MenuGroup = UiText.MenuUtilities,
            Keywords = ["tùy chọn", "thiết lập", "lĩnh vực", "giá xuất kho", "thuế gtgt", "khấu hao", "chính sách kế toán"],
        };
        yield return new ModuleDefinition("account-rules", AccountRulesPageTexts.Title, "sum", UiText.GroupReportsSystem, typeof(AccountRulesPage), Permissions.AccountView)
        {
            Order = order++,
            MenuGroup = UiText.MenuUtilities,
            Keywords = ["tài khoản", "đối ứng", "phiếu thu", "phiếu chi", "báo có", "báo nợ", "mua hàng", "bán hàng"],
        };
        yield return Pending("system", UiText.System, "gear", UiText.GroupReportsSystem, UiText.MenuUtilities) with { Keywords = ["chế độ kế toán", "người dùng", "phân quyền"] };

        // Generic catalogs opened from Danh mục hub or Ctrl+K.
        var inventorySectors = BusinessSector.Trade | BusinessSector.Manufacturing | BusinessSector.Construction;
        yield return new ModuleDefinition("catalog-items", UiText.CatalogItems, "box", UiText.GroupCatalogs, typeof(ItemCatalogPage), Permissions.CatalogView,
            ["vật tư", "hàng hóa", "dịch vụ", "thành phẩm", "công cụ", "danh mục"])
        {
            Order = order++,
            MenuGroup = UiText.MenuUtilities,
            ShowInSidebar = false,
            ShowInMenu = false,
            Sectors = inventorySectors,
        };
        yield return GenericCatalog("catalog-warehouses", "warehouses", UiText.CatalogWarehouses, "box", ["kho", "152", "156", "danh mục"], inventorySectors);
        yield return GenericCatalog("catalog-item-groups", "item-groups", UiText.CatalogItemGroups, "folder", ["nhóm vật tư", "nhóm hàng hóa", "danh mục"], inventorySectors);
        yield return GenericCatalog("catalog-units", "units", UiText.CatalogUnits, "list", ["đơn vị tính", "đvt", "danh mục"], inventorySectors);

        yield return GenericCatalog("catalog-transfer-accounts", "transfer-accounts", UiText.CatalogTransferAccounts, "sum", ["tài khoản kết chuyển", "kết chuyển", "danh mục"]);
        yield return GenericCatalog("catalog-default-accounts", "default-accounts", UiText.CatalogDefaultAccounts, "sum", ["tài khoản ngầm định", "ngầm định", "danh mục"]);

        var costingSectors = BusinessSector.Manufacturing | BusinessSector.Construction;
        yield return GenericCatalog("catalog-cost-objects", "cost-objects", UiText.CatalogCostObjects, "cost", ["đối tượng tập hợp chi phí", "154", "danh mục"], costingSectors);
        yield return GenericCatalog("catalog-cost-items", "cost-items", UiText.CatalogCostItems, "cost", ["khoản mục chi phí", "chi phí", "danh mục"], costingSectors);
        yield return GenericCatalog("catalog-projects", "projects", UiText.CatalogProjects, "cost", ["công trình", "dự án", "danh mục"], costingSectors);
        yield return GenericCatalog("catalog-project-types", "project-types", UiText.CatalogProjectTypes, "folder", ["loại công trình", "danh mục"], costingSectors);

        yield return new ModuleDefinition("catalog-banks", UiText.CatalogBanks, "bank", UiText.GroupCatalogs, typeof(BankList), Permissions.CatalogView, ["ngân hàng", "danh mục"])
        {
            Order = order++,
            MenuGroup = UiText.MenuUtilities,
            ShowInSidebar = false,
            ShowInMenu = false,
        };
        yield return new ModuleDefinition("catalog-bank-accounts", UiText.CatalogBankAccounts, "bank", UiText.GroupCatalogs, typeof(BankAccountCatalog), Permissions.BankAccountView, ["tài khoản ngân hàng", "112", "danh mục"])
        {
            Order = order++,
            MenuGroup = UiText.MenuUtilities,
            ShowInSidebar = false,
            ShowInMenu = false,
        };
        yield return GenericCatalog("catalog-org-units", "org-units", UiText.CatalogOrgUnits, "users", ["cơ cấu tổ chức", "chi nhánh", "phòng ban", "danh mục"]);
        yield return GenericCatalog("catalog-tool-types", "tool-types", UiText.CatalogToolTypes, "tool", ["loại công cụ dụng cụ", "ccdc", "153", "242", "danh mục"]);
        yield return GenericCatalog("catalog-asset-types", "asset-types", UiText.CatalogAssetTypes, "asset", ["loại tài sản cố định", "tscđ", "211", "danh mục"]);
        yield return GenericCatalog("catalog-excise-tax", "excise-tax", UiText.CatalogExciseTax, "tax", ["biểu thuế tiêu thụ đặc biệt", "ttđb", "danh mục"]);
        yield return GenericCatalog("catalog-resource-tax", "resource-tax", UiText.CatalogResourceTax, "tax", ["biểu thuế tài nguyên", "tài nguyên", "danh mục"]);
        yield return GenericCatalog("catalog-payment-terms", "payment-terms", UiText.CatalogPaymentTerms, "list", ["điều khoản thanh toán", "hạn nợ", "danh mục"]);
        yield return GenericCatalog("catalog-cashflow-items", "cashflow-items", UiText.CatalogCashflowItems, "cash", ["mục thu chi", "thu chi", "danh mục"]);
        yield return GenericCatalog("catalog-stat-codes", "stat-codes", UiText.CatalogStatCodes, "list", ["mã thống kê", "danh mục"]);
        yield return GenericCatalog("catalog-currencies", "currencies", UiText.CatalogCurrencies, "cash", ["loại tiền", "ngoại tệ", "danh mục"]);
        yield return GenericCatalog("catalog-voucher-types", "voucher-types", UiText.CatalogVoucherTypes, "inv", ["loại chứng từ", "chứng từ", "danh mục"]);
        yield return GenericCatalog("catalog-attendance-codes", "attendance-codes", UiText.CatalogAttendanceCodes, "pay", ["ký hiệu chấm công", "chấm công", "danh mục"]);
        yield return GenericCatalog("catalog-income-tax-brackets", "income-tax-brackets", UiText.CatalogIncomeTaxBrackets, "tax", ["biểu tính thuế thu nhập", "thuế tncn", "danh mục"]);

        yield return new ModuleDefinition("einvoice-admin", UiText.EInvoiceAdmin, "inv", UiText.GroupBusiness, typeof(ModuleWorkspace))
        {
            Order = order++,
            MenuGroup = UiText.MenuBusiness,
            Keywords = ["hóa đơn điện tử", "cổng thuế", "lịch sử tải", "chờ tải lại", "captcha"],
        };

        yield return new ModuleDefinition("einvoice-runs", UiText.EInvoiceRuns, "rep", UiText.GroupBusiness, typeof(PortalRunsPage), Permissions.VoucherView)
        {
            Order = order++,
            MenuGroup = UiText.MenuBusiness,
            Keywords = ["lượt tải", "lịch sử", "hóa đơn", "cổng thuế"],
        };

        yield return new ModuleDefinition("einvoice-pending", UiText.EInvoicePending, "list", UiText.GroupBusiness, typeof(PortalPendingPage), Permissions.VoucherView)
        {
            Order = order++,
            MenuGroup = UiText.MenuBusiness,
            Keywords = ["chờ tải", "lỗi tải", "tải lại", "hóa đơn", "cổng thuế"],
        };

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
