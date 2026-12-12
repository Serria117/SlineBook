using SlineBook.Domain.Policies;
using SlineBook.UI.Pages;
using SlineBook.UI.Shell;

namespace SlineBook.UI.Tests;

public class ModuleRegistryTests
{
    private static ModuleRegistry Registry() => new(BuiltInModules.All(includeDeveloperPages: false));

    [Theory]
    [InlineData("tien mat", "cash")]
    [InlineData("TIỀN MẶT", "cash")]
    [InlineData("ngan hang", "bank")]
    [InlineData("gia thanh", "costing")]
    [InlineData("khau hao", "fixed-assets")]
    [InlineData("111", "cash")]
    public void Search_ignores_case_and_vietnamese_diacritics(string text, string expectedId)
    {
        Registry().Search(text, permissions: null).Select(m => m.Id).ShouldContain(expectedId);
    }

    [Fact]
    public void Search_ranks_title_prefix_first()
    {
        Registry().Search("bao", permissions: null)[0].Id.ShouldBe("reports");
    }

    [Fact]
    public void Empty_search_lists_visible_modules_in_order()
    {
        var result = Registry().Search("  ", permissions: null, max: 100);

        result[0].Id.ShouldBe("dashboard");
        result.Count.ShouldBe(Registry().All.Count);
    }

    [Fact]
    public void Normalize_removes_diacritics_and_maps_d_stroke()
    {
        ModuleRegistry.Normalize("  Đối tượng Kế Toán ").ShouldBe("doi tuong ke toan");
    }

    [Fact]
    public void Modules_requiring_a_permission_are_hidden_without_it()
    {
        var registry = new ModuleRegistry(
        [
            new ModuleDefinition("open", "Mở", "list", string.Empty, typeof(Dashboard)) { Order = 0 },
            new ModuleDefinition("secret", "Đối tượng", "list", string.Empty, typeof(Dashboard), Permission: "Partner.View") { Order = 1 },
        ]);

        registry.Visible(new HashSet<string>()).Select(m => m.Id).ShouldBe(["open"]);
        registry.Visible(new HashSet<string> { "Partner.View" }).Count.ShouldBe(2);
        registry.Visible(permissions: null).Count.ShouldBe(2);
        registry.Search("doi tuong", new HashSet<string>()).ShouldBeEmpty();
    }

    [Fact]
    public void Duplicate_module_ids_are_rejected()
    {
        Should.Throw<InvalidOperationException>(() => new ModuleRegistry(
        [
            new ModuleDefinition("a", "A", "list", string.Empty, typeof(Dashboard)),
            new ModuleDefinition("a", "B", "list", string.Empty, typeof(Dashboard)),
        ]));
    }

    [Fact]
    public void Sidebar_lists_the_workspaces_in_display_order_with_setup_pinned()
    {
        var sidebar = Registry().All.Where(m => m.ShowInSidebar).OrderBy(m => m.Order).Select(m => m.Id).ToList();

        sidebar.ShouldBe(
        [
            "dashboard", "cash", "bank", "general-ledger", "purchase", "sales", "einvoice-admin", "inventory",
            "tools", "fixed-assets", "payroll", "tax", "costing", "reports", "catalogs", "setup",
        ]);
        Registry().Find("setup")!.PinToBottom.ShouldBeTrue();
    }

    [Fact]
    public void Child_modules_keep_their_id_and_belong_to_a_workspace()
    {
        var registry = Registry();

        registry.Find("cash-receipts")!.ParentId.ShouldBe("cash");
        registry.Find("settlement")!.ParentId.ShouldBe("general-ledger");
        registry.Find("account-ledger")!.ParentId.ShouldBe("reports");
        registry.Find("opening-balances")!.ParentId.ShouldBe("setup");
        registry.Find("einvoice-runs")!.ParentId.ShouldBe("einvoice-admin");
        registry.Find("einvoice-pending")!.ParentId.ShouldBe("einvoice-admin");
        registry.All.Where(m => m.ParentId is not null).ShouldAllBe(m => !m.ShowInSidebar && registry.Find(m.ParentId!) != null);
        registry.Search("phieu thu", null).Select(m => m.Id).ShouldContain("cash-receipts");
    }

    [Fact]
    public void A_workspace_without_visible_sub_tabs_is_hidden()
    {
        var visible = Registry().Visible(new HashSet<string>()).Select(m => m.Id).ToList();

        visible.ShouldNotContain("cash");
        visible.ShouldNotContain("setup");
        visible.ShouldNotContain("purchase");
    }

    [Fact]
    public void Every_built_in_icon_has_path_data()
    {
        foreach (var module in BuiltInModules.All(includeDeveloperPages: true))
        {
            ModuleIcons.Paths.ShouldContainKey(module.Icon);
        }
    }

    [Fact]
    public void Modules_follow_the_business_sectors_of_the_dataset()
    {
        var service = Registry().Visible(null, BusinessSector.Service).Select(m => m.Id).ToList();
        service.ShouldNotContain("inventory");
        service.ShouldNotContain("costing");
        service.ShouldContain("accounts");

        var trade = Registry().Visible(null, BusinessSector.Trade).Select(m => m.Id).ToList();
        trade.ShouldContain("inventory");
        trade.ShouldNotContain("costing");

        Registry().Visible(null, BusinessSector.Construction).Select(m => m.Id).ShouldContain("costing");
        Registry().Visible(null).Select(m => m.Id).ShouldContain("costing");
        Registry().Search("gia thanh", null, sectors: BusinessSector.Service).ShouldNotContain(m => m.Id == "costing");
    }

    [Fact]
    public void Partner_catalog_modules_need_partner_view_and_are_found_by_search()
    {
        var registry = Registry();
        registry.Visible(new HashSet<string>()).Select(m => m.Id).ShouldNotContain("customers");
        registry.Visible(new HashSet<string> { "Partner.View" }).Select(m => m.Id).ShouldContain("customers");
        registry.Search("nha cung cap", permissions: null)[0].Id.ShouldBe("suppliers");
        registry.Search("nhom kh", permissions: null).Select(m => m.Id).ShouldContain("partner-groups");
    }

    [Fact]
    public void Catalog_hub_is_in_reports_and_catalogs_while_child_catalogs_stay_searchable()
    {
        var registry = Registry();

        var catalogsHub = registry.Find("catalogs");
        catalogsHub.ShouldNotBeNull();
        catalogsHub.Group.ShouldBe(UiText.GroupReportsCatalogs);
        catalogsHub.ShowInSidebar.ShouldBeTrue();
        catalogsHub.ShowInMenu.ShouldBeTrue();

        foreach (var id in new[] { "customers", "accounts", "catalog-warehouses" })
        {
            var module = registry.Find(id);
            module.ShouldNotBeNull();
            module.ShowInSidebar.ShouldBeFalse();
            module.ShowInMenu.ShouldBeFalse();
        }

        registry.Search("khach hang", permissions: null).Select(m => m.Id).ShouldContain("customers");
        registry.Search("tai khoan", permissions: null).Select(m => m.Id).ShouldContain("accounts");
        registry.Search("kho", permissions: null, sectors: BusinessSector.Trade).Select(m => m.Id).ShouldContain("catalog-warehouses");
        registry.Search("kho", permissions: null, sectors: BusinessSector.Service).Select(m => m.Id).ShouldNotContain("catalog-warehouses");
    }
}
