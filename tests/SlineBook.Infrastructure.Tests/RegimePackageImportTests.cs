using SlineBook.Domain.Accounts;
using SlineBook.Infrastructure.Persistence.DatasetDb;
using SlineBook.Infrastructure.Regimes;
using SlineBook.Regimes.Catalog;
using SlineBook.Regimes.Format;

namespace SlineBook.Infrastructure.Tests;

public sealed class RegimePackageImportTests
{
    private static readonly BuiltInRegimeCatalog Catalog = new();

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "SlineBook.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("SlineBook.sln not found above the test output folder.");
    }

    [Fact]
    public void Importing_the_docs_workbook_reproduces_the_embedded_packages()
    {
        var workbook = Path.Combine(RepoRoot(), "docs", "Danh_muc_tai_khoan_ke_toan_TT133_TT200_TT99_v2.xlsx");

        var imported = RegimeWorkbookImporter.Import(workbook, RegimePackageFiles.DefaultVersion);

        imported.Select(p => p.Code).ShouldBe(["TT133", "TT200", "TT99"], ignoreOrder: true);
        foreach (var package in imported)
        {
            RegimePackageSerializer.Serialize(package)
                .ShouldBe(RegimePackageSerializer.Serialize(Catalog.GetPackage(package.Code)!), $"{package.Code}: re-run import-regimes");
        }
    }

    [Theory]
    [InlineData(false, 156)]
    [InlineData(true, 233)]
    public void Tt99_seed_includes_suggested_accounts_only_on_request(bool includeSuggested, int expected)
    {
        var accounts = DatasetSeeder.BuildAccounts(Catalog.GetPackage("TT99")!, includeSuggested);

        accounts.Count.ShouldBe(expected);
        accounts.Count(a => a.Origin == AccountOrigin.Suggested).ShouldBe(includeSuggested ? 77 : 0);
        accounts.Where(a => a.Level > 1).ShouldAllBe(a => a.ParentId != null);
    }

    [Fact]
    public void Chart_upgrade_adds_missing_accounts_renames_regime_accounts_and_keeps_user_accounts()
    {
        var package = Catalog.GetPackage("TT200")!;
        var existing = DatasetSeeder.BuildAccounts(package, includeSuggested: false);
        var cash = existing.Single(a => a.Number == "111");
        var user = Account.CreateDetail(cash, "1118", "Quỹ chi nhánh");
        existing.Add(user);
        existing.RemoveAll(a => a.Number is "1111" or "1112");
        existing.Single(a => a.Number == "112").ApplyRegimeName("Tên cũ");

        var (added, renamed) = DatasetSeeder.PlanChartUpgrade(package, existing, includeSuggested: false);

        added.Select(a => a.Number).ShouldBe(["1111", "1112"], ignoreOrder: true);
        added.ShouldAllBe(a => a.ParentId == cash.Id);
        renamed.ShouldBe(1);
        existing.Single(a => a.Number == "112").Name.ShouldBe(package.FindAccount("112")!.Name);
        user.Name.ShouldBe("Quỹ chi nhánh");
    }
}
