using SlineBook.Application.Datasets;
using SlineBook.Domain.Accounts;
using SlineBook.Regimes.Catalog;
using SlineBook.Regimes.Format;

namespace SlineBook.Application.Tests;

/// <summary>The embedded packages must match the statistics sheet of the owner's v2 workbook.</summary>
public class RegimePackageTests
{
    private static readonly BuiltInRegimeCatalog Catalog = new();

    [Theory]
    [InlineData("TT133", 123, 49, 0)]
    [InlineData("TT200", 237, 76, 0)]
    [InlineData("TT99", 156, 71, 77)]
    public void Package_account_counts_match_the_workbook(string code, int regimeAccounts, int level1, int suggested)
    {
        var package = Catalog.GetPackage(code).ShouldNotBeNull();

        package.Accounts.Count(a => !a.Suggested).ShouldBe(regimeAccounts);
        package.Accounts.Count(a => a.Level == 1).ShouldBe(level1);
        package.Accounts.Count(a => a.Suggested).ShouldBe(suggested);
        RegimePackageSerializer.Validate(package).ShouldBeEmpty();
    }

    [Fact]
    public void Regimes_are_listed_newest_first()
    {
        Catalog.GetAvailable().Select(r => r.Code).ShouldBe(["TT99", "TT200", "TT133"]);
    }

    [Fact]
    public void Tt99_renames_and_abolishes_accounts()
    {
        var tt99 = Catalog.GetPackage("TT99")!;

        tt99.FindAccount("112")!.Name.ShouldBe("Tiền gửi không kỳ hạn");
        tt99.FindAccount("111")!.Nature.ShouldBe(BalanceNature.Debit);
        tt99.FindAccount("1111")!.Suggested.ShouldBeTrue();
        tt99.Mappings.ShouldContain(m => m.Number == "611" && m.Kind == AccountMappingKind.Abolished);
        tt99.Mappings.ShouldContain(m => m.Number == "3524" && m.Kind == AccountMappingKind.Redirected && m.Target == "3525");
    }

    [Fact]
    public void Tt133_maps_merged_accounts_to_their_targets()
    {
        var tt133 = Catalog.GetPackage("TT133")!;

        tt133.Mappings.ShouldContain(m => m.Number == "621" && m.Target == "154");
        tt133.Mappings.ShouldContain(m => m.Number == "641" && m.Target == "6421");
        tt133.Mappings.ShouldContain(m => m.Number == "521" && m.Target == "511");
        tt133.FindAccount("621").ShouldBeNull();
    }

    [Fact]
    public void Validation_reports_orphans_and_bad_mappings()
    {
        var broken = new RegimePackage
        {
            Code = "X",
            Version = "1",
            Name = "X",
            ShortName = "X",
            Accounts =
            [
                new PackageAccount("111", "Tiền mặt", 1, null, BalanceNature.Debit, AccountCategory.Asset),
                new PackageAccount("1121", "Mồ côi", 2, "112", BalanceNature.Debit, AccountCategory.Asset),
            ],
            Mappings = [new AccountMapping("621", AccountMappingKind.Redirected, "154", "(Gộp vào TK 154)")],
        };

        var errors = RegimePackageSerializer.Validate(broken);

        errors.ShouldContain(e => e.Contains("parent 112 missing"));
        errors.ShouldContain(e => e.Contains("target 154 missing"));
    }

    [Fact]
    public void Serialization_round_trips()
    {
        var tt200 = Catalog.GetPackage("TT200")!;
        var copy = RegimePackageSerializer.Deserialize(RegimePackageSerializer.Serialize(tt200));

        copy.Accounts.ShouldBe(tt200.Accounts);
        copy.Mappings.ShouldBe(tt200.Mappings);
    }

    [Theory]
    [InlineData("2026.2", "2026.1", true)]
    [InlineData("2026.10", "2026.9", true)]
    [InlineData("2026.1", "2026.1", false)]
    [InlineData("2026.1", "2027", false)]
    public void Package_versions_compare_numerically(string candidate, string current, bool newer)
    {
        PackageVersions.IsNewer(candidate, current).ShouldBe(newer);
    }
}
