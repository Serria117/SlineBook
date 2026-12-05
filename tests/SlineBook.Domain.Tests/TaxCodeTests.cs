using SlineBook.Domain.TaxCodes;

namespace SlineBook.Domain.Tests;

public sealed class TaxCodeTests
{
    [Theory]
    [InlineData("0101234567", TaxCodeKind.Enterprise)]
    [InlineData("0101234567-001", TaxCodeKind.Branch)]
    [InlineData("001099012345", TaxCodeKind.PersonalId)]
    [InlineData(" 0101 234567 ", TaxCodeKind.Enterprise)]
    public void Accepts_supported_formats(string input, TaxCodeKind kind)
    {
        TaxCode.TryParse(input, out var taxCode).ShouldBeTrue();
        taxCode!.Kind.ShouldBe(kind);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("123456789")]
    [InlineData("01012345678")]
    [InlineData("0101234567-01")]
    [InlineData("0101234567001")]
    [InlineData("01012345AB")]
    public void Rejects_other_formats(string? input)
    {
        TaxCode.TryParse(input, out _).ShouldBeFalse();
    }
}
