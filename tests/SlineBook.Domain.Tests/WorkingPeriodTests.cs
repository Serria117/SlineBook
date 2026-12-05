using SlineBook.Domain.Common;
using SlineBook.Domain.Datasets;
using SlineBook.Domain.Master;

namespace SlineBook.Domain.Tests;

public sealed class WorkingPeriodTests
{
    [Fact]
    public void Fiscal_year_starting_in_april_spans_two_calendar_years()
    {
        var year = FiscalYear.Containing(new DateOnly(2027, 2, 10), startMonth: 4);
        year.Year.ShouldBe(2026);
        year.Start.ShouldBe(new DateOnly(2026, 4, 1));
        year.End.ShouldBe(new DateOnly(2027, 3, 31));
    }

    [Theory]
    [InlineData("2025-12-31", null, false)]
    [InlineData("2026-01-01", null, true)]
    [InlineData("2026-03-31", "2026-03-31", false)]
    [InlineData("2026-04-01", "2026-03-31", true)]
    public void Posting_is_open_after_start_and_after_lock_date(string date, string? lockDate, bool open)
    {
        PostingDateRules.IsOpen(
                DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture),
                new DateOnly(2026, 1, 1),
                lockDate is null ? null : DateOnly.Parse(lockDate, System.Globalization.CultureInfo.InvariantCulture))
            .ShouldBe(open);
    }

    [Fact]
    public void Dataset_alias_is_trimmed_and_key_is_case_insensitive()
    {
        var dataset = new Dataset(Guid.NewGuid(), "  Dữ liệu 2026 ", "sline_c_x", "TT200", "2026.1", new DateOnly(2026, 1, 1), 1);
        dataset.Alias.ShouldBe("Dữ liệu 2026");
        dataset.AliasKey.ShouldBe(Dataset.AliasKeyOf("dữ liệu 2026"));
        Should.Throw<DomainException>(() => Dataset.NormalizeAlias("   "));
    }
}
