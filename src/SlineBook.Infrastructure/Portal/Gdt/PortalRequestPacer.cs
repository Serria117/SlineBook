using System.Diagnostics;
using System.Net;

namespace SlineBook.Infrastructure.Portal.Gdt;

/// <summary>
/// Keeps the request rate to the e-invoice portal polite, shared by the whole application: at least one second plus
/// a random 0–350 ms between requests, and a cooldown after HTTP 429. Ported from SlineEtax (ADR-062); the clock,
/// delay and jitter are injected so tests need no real waiting.
/// </summary>
public sealed class PortalRequestPacer : IDisposable
{
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan DefaultCooldown = TimeSpan.FromSeconds(5);
    public const int MaxJitterMilliseconds = 350;

    /// <summary>One pacer for every fetch in the process, so two tabs cannot double the rate.</summary>
    public static PortalRequestPacer Shared { get; } = new();

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Func<TimeSpan> _now;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Func<int> _jitter;
    private readonly Func<DateTimeOffset> _utcNow;
    private TimeSpan _nextAllowed;

    public PortalRequestPacer()
        : this(
            () => Stopwatch.GetElapsedTime(0),
            (duration, cancellationToken) => Task.Delay(duration, cancellationToken),
            () => Random.Shared.Next(0, MaxJitterMilliseconds + 1),
            () => DateTimeOffset.UtcNow)
    {
    }

    public PortalRequestPacer(
        Func<TimeSpan> now,
        Func<TimeSpan, CancellationToken, Task> delay,
        Func<int> jitterMilliseconds,
        Func<DateTimeOffset>? utcNow = null)
    {
        _now = now;
        _delay = delay;
        _jitter = jitterMilliseconds;
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>Waits between two downloads of the same run; the portal counts them separately from plain requests.</summary>
    public Task DelayBetweenDownloadsAsync(CancellationToken cancellationToken) =>
        _delay(Interval(), cancellationToken);

    /// <summary>
    /// Runs one request, waiting until the shared rate allows it, and takes the 429 cooldown into account.
    /// The response is returned as-is; the caller decides what it means.
    /// </summary>
    public async Task<HttpResponseMessage> SendAsync(
        Func<CancellationToken, Task<HttpResponseMessage>> send,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(send);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            while (_nextAllowed > _now())
            {
                var remaining = _nextAllowed - _now();
                if (remaining <= TimeSpan.Zero)
                {
                    break;
                }

                await _delay(remaining > TimeSpan.FromSeconds(30) ? TimeSpan.FromSeconds(30) : remaining, cancellationToken)
                    .ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            _nextAllowed = _now() + Interval();

            var response = await send(cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                _nextAllowed = _now() + Cooldown(response) + Jitter();
            }

            return response;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>How long the portal asked us to wait; without a header, the safe default.</summary>
    private TimeSpan Cooldown(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        var cooldown = retryAfter?.Delta
            ?? (retryAfter?.Date is { } date ? date - _utcNow() : DefaultCooldown);
        return cooldown < MinimumInterval ? MinimumInterval : cooldown;
    }

    private TimeSpan Interval() => MinimumInterval + Jitter();

    private TimeSpan Jitter() => TimeSpan.FromMilliseconds(Math.Clamp(_jitter(), 0, MaxJitterMilliseconds));

    public void Dispose() => _gate.Dispose();
}
