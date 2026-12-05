using SlineBook.Application.Datasets;
using SlineBook.Regimes.Catalog;

namespace SlineBook.Application.Tests;

public sealed class CreateDatasetValidatorTests
{
    private readonly CreateDatasetValidator _validator = new(new BuiltInRegimeCatalog());

    private static CreateDatasetCommand Valid() =>
        new(null, new NewCompanyInput("Công ty A", "0101234567", null), "Dữ liệu A", "TT200", new DateOnly(2026, 1, 1));

    [Fact]
    public void Valid_command_passes_and_TT200_from_2026_is_allowed()
    {
        _validator.Validate(Valid()).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Rejects_unknown_regime_bad_tax_code_and_missing_company()
    {
        _validator.Validate(Valid() with { RegimeCode = "TT48" }).IsValid.ShouldBeFalse();
        _validator.Validate(Valid() with { NewCompany = new("Công ty A", "12345", null) }).IsValid.ShouldBeFalse();
        _validator.Validate(Valid() with { NewCompany = null }).IsValid.ShouldBeFalse();
        _validator.Validate(Valid() with { Alias = " " }).IsValid.ShouldBeFalse();
        _validator.Validate(Valid() with { FiscalYearStartMonth = 13 }).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Tax_code_is_optional_for_new_company()
    {
        _validator.Validate(Valid() with { NewCompany = new("Công ty B", null, null) }).IsValid.ShouldBeTrue();
    }
}
