using SlineBook.Application.Opening;

namespace SlineBook.Application.Tests;

public class OpeningImportTests
{
    [Fact]
    public void A_row_has_text_amounts_in_invariant_format()
    {
        var row = new OpeningExcelRow(4, "11211", null, "1000000.5", null);

        row.Debit.ShouldBe("1000000.5");
        row.Credit.ShouldBeNull();
    }
}
