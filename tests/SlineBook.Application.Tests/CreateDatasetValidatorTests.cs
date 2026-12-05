using SlineBook.Application.Datasets;
using SlineBook.Domain.Policies;
using SlineBook.Regimes.Catalog;

namespace SlineBook.Application.Tests;

public sealed class CreateDatasetValidatorTests
{
    private readonly CreateDatasetValidator _validator = new(new BuiltInRegimeCatalog());

    private static CreateDatasetCommand Valid() =>
        new(Guid.NewGuid(), "Dữ liệu A", "TT200", new DateOnly(2026, 1, 1));

    [Fact]
    public void Valid_command_passes_and_TT200_from_2026_is_allowed()
    {
        _validator.Validate(Valid()).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Rejects_unknown_regime_missing_company_blank_alias_and_bad_month()
    {
        _validator.Validate(Valid() with { RegimeCode = "TT48" }).IsValid.ShouldBeFalse();
        _validator.Validate(Valid() with { CompanyId = Guid.Empty }).IsValid.ShouldBeFalse();
        _validator.Validate(Valid() with { Alias = " " }).IsValid.ShouldBeFalse();
        _validator.Validate(Valid() with { FiscalYearStartMonth = 13 }).IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData("Công ty A", null, true)]
    [InlineData("Công ty A", "0101234567-001", true)]
    [InlineData("Công ty A", "12345", false)]
    [InlineData("", null, false)]
    public void Company_requires_name_and_tax_code_is_optional_but_must_be_well_formed(string name, string? taxCode, bool valid)
    {
        new CreateCompanyValidator().Validate(new CreateCompanyCommand(name, taxCode, null)).IsValid.ShouldBe(valid);
    }

    [Fact]
    public void Business_settings_require_a_sector_and_valid_decimals()
    {
        _validator.Validate(Valid() with { Policies = new InitialPolicies(Sectors: BusinessSector.None) }).IsValid.ShouldBeFalse();
        _validator.Validate(Valid() with { Policies = new InitialPolicies(QuantityDecimals: 7) }).IsValid.ShouldBeFalse();
        _validator.Validate(Valid() with { Policies = new InitialPolicies(Sectors: BusinessSector.Service | BusinessSector.Construction) }).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Periodic_inventory_is_refused_for_TT99()
    {
        var periodic = new InitialPolicies(InventorySystem: InventorySystem.Periodic);

        _validator.Validate(Valid() with { RegimeCode = "TT99", Policies = periodic }).IsValid.ShouldBeFalse();
        _validator.Validate(Valid() with { Policies = periodic }).IsValid.ShouldBeTrue();
    }
}
