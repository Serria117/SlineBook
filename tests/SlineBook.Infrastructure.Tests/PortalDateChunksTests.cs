using SlineBook.Application.Portal;

namespace SlineBook.Infrastructure.Tests;

/// <summary>Cutting a period to the length the portal allows (ADR-062).</summary>
public sealed class PortalDateChunksTests
{
    [Fact]
    public void Cuts_a_long_period_into_pieces_that_cover_it_without_overlap()
    {
        var chunks = PortalDateChunks.Split(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), 10);

        chunks.ShouldBe([
            (new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 10)),
            (new DateOnly(2026, 10, 11), new DateOnly(2026, 10, 20)),
            (new DateOnly(2026, 10, 21), new DateOnly(2026, 10, 30)),
            (new DateOnly(2026, 10, 31), new DateOnly(2026, 10, 31)),
        ]);
    }

    [Theory]
    [InlineData("2026-10-05", "2026-10-05")]
    [InlineData("2026-10-01", "2026-10-10")]
    public void Keeps_a_period_the_portal_already_allows_whole(string from, string to)
    {
        var start = DateOnly.ParseExact(from, "yyyy-MM-dd");
        var end = DateOnly.ParseExact(to, "yyyy-MM-dd");

        PortalDateChunks.Split(start, end, 10).ShouldBe([(start, end)]);
    }
}
