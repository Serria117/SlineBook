namespace SlineBook.Application.Abstractions;

public interface IClock
{
    DateTimeOffset Now { get; }

    DateOnly Today { get; }
}

public sealed class SystemClock : IClock
{
    // UTC: PostgreSQL timestamptz only accepts offset 0 through Npgsql.
    public DateTimeOffset Now => DateTimeOffset.UtcNow;

    public DateOnly Today => DateOnly.FromDateTime(DateTime.Now);
}
