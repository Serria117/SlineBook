using SlineBook.Application.Banking;

namespace SlineBook.Application.Tests;

public sealed class BankAccountRulesTests
{
    [Fact]
    public void NextChildNumber_StartsAt01()
        => Assert.Equal("112101", BankAccountRules.NextChildNumber("1121", []));

    [Fact]
    public void NextChildNumber_SkipsTaken()
        => Assert.Equal("112103", BankAccountRules.NextChildNumber("1121", ["112101", "112102"]));

    [Fact]
    public void NextChildNumber_ReturnsNull_WhenAllTaken()
    {
        var all = Enumerable.Range(1, 99).Select(i => "1121" + i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Null(BankAccountRules.NextChildNumber("1121", all));
    }

    [Theory]
    [InlineData("112", true)]
    [InlineData("1121", true)]
    [InlineData("111", false)]
    public void IsDepositNumber(string number, bool expected)
        => Assert.Equal(expected, BankAccountRules.IsDepositNumber(number));
}
