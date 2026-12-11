namespace SlineBook.Infrastructure.Tests;

/// <summary>
/// A clock that only moves when something waits on it, so tests of the request pacer never sleep.
/// </summary>
internal sealed class VirtualClock
{
    private TimeSpan _now;

    public TimeSpan Read() => _now;

    public Task Delay(TimeSpan duration)
    {
        _now += duration;
        return Task.CompletedTask;
    }
}
