namespace SlineBook.UI.Tests;

public sealed class StoreSyncTextsTests
{
    private static DateOnly Day(int month, int day) => new(2026, month, day);

    [Fact]
    public void Consecutive_days_become_one_range_in_date_order()
    {
        var ranges = StoreSyncTexts.DayRanges([Day(2, 1), Day(1, 31), Day(1, 29), Day(1, 30), Day(2, 5), Day(2, 1)]);

        ranges.ShouldBe(["29/01/2026 – 01/02/2026", "05/02/2026"]);
    }

    [Fact]
    public void No_days_give_no_ranges() => StoreSyncTexts.DayRanges([]).ShouldBeEmpty();

    [Fact]
    public void Last_sync_is_shown_in_local_time()
    {
        var local = new DateTime(2026, 3, 5, 14, 7, 0, DateTimeKind.Local);

        StoreSyncTexts.LastSyncedText(new DateTimeOffset(local).ToUniversalTime()).ShouldBe("Đồng bộ lần cuối: 05/03/2026 14:07");
        StoreSyncTexts.LastSyncedText(null).ShouldBe(StoreSyncTexts.NeverSynced);
    }

    [Fact]
    public void Expiry_shows_the_local_date_and_never_negative_days()
    {
        var local = new DateTimeOffset(new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Local));

        StoreSyncTexts.ExpiryText(local, 7).ShouldBe("Hết hạn 31/12/2026 (còn 7 ngày)");
        StoreSyncTexts.ExpiryText(local, -1).ShouldBe("Hết hạn 31/12/2026 (còn 0 ngày)");
    }
}
