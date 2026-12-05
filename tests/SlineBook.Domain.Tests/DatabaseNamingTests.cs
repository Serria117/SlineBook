using SlineBook.Domain.Datasets;
using SlineBook.Domain.TaxCodes;

namespace SlineBook.Domain.Tests;

public sealed class DatabaseNamingTests
{
    [Fact]
    public void Uses_tax_code_and_replaces_dash()
    {
        DatabaseNaming.NextAvailable(TaxCode.Parse("0101234567-001"), new HashSet<string>())
            .ShouldBe("sline_c_0101234567_001");
    }

    [Fact]
    public void Appends_two_digit_suffix_when_name_is_taken()
    {
        var taken = new HashSet<string> { "sline_c_0101234567", "sline_c_0101234567_02" };
        DatabaseNaming.NextAvailable(TaxCode.Parse("0101234567"), taken).ShouldBe("sline_c_0101234567_03");
    }

    [Fact]
    public void Without_tax_code_uses_random_lowercase_name()
    {
        var name = DatabaseNaming.NextAvailable(null, new HashSet<string>());
        name.ShouldMatch("^sline_c_[a-z0-9]{8}$");
        DatabaseNaming.IsValidDatasetDatabaseName(name).ShouldBeTrue();
    }

    [Theory]
    [InlineData("sline_master", false)]
    [InlineData("sline_c_abc;drop", false)]
    [InlineData("sline_c_0101234567", true)]
    public void Validates_dataset_database_names(string name, bool valid)
    {
        DatabaseNaming.IsValidDatasetDatabaseName(name).ShouldBe(valid);
    }
}
