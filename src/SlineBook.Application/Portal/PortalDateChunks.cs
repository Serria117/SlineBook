namespace SlineBook.Application.Portal;

/// <summary>Splits a date range into the pieces the portal allows, shortest last.</summary>
public static class PortalDateChunks
{
    /// <summary>
    /// The portal states its own limit in the error text, so the range is cut only after it says so.
    /// The pieces never overlap and together cover the whole range.
    /// </summary>
    public static IReadOnlyList<(DateOnly From, DateOnly To)> Split(DateOnly from, DateOnly to, int limitDays)
    {
        if (limitDays < 1)
        {
            limitDays = 1;
        }

        var chunks = new List<(DateOnly From, DateOnly To)>();
        var start = from;
        while (start <= to)
        {
            var end = start.AddDays(limitDays - 1);
            if (end > to)
            {
                end = to;
            }

            chunks.Add((start, end));
            start = end.AddDays(1);
        }

        return chunks;
    }
}
