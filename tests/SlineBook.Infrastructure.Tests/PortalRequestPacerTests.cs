using System.Net;
using SlineBook.Infrastructure.Portal.Gdt;

namespace SlineBook.Infrastructure.Tests;

/// <summary>The request rate kept towards the e-invoice portal (ADR-062); virtual time, no waiting.</summary>
public sealed class PortalRequestPacerTests
{
    private static (PortalRequestPacer Pacer, VirtualClock Clock) Create(int jitterMilliseconds = 0)
    {
        var clock = new VirtualClock();
        var pacer = new PortalRequestPacer(
            clock.Read,
            (duration, _) => clock.Delay(duration),
            () => jitterMilliseconds,
            () => DateTimeOffset.UtcNow);
        return (pacer, clock);
    }

    private static Func<CancellationToken, Task<HttpResponseMessage>> Respond(HttpStatusCode status) =>
        _ => Task.FromResult(new HttpResponseMessage(status));

    [Fact]
    public async Task Keeps_one_second_between_requests()
    {
        var (pacer, clock) = Create();
        using var _ = pacer;

        for (var i = 0; i < 3; i++)
        {
            await pacer.SendAsync(Respond(HttpStatusCode.OK), TestContext.Current.CancellationToken);
        }

        clock.Read().ShouldBe(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Adds_the_jitter_to_every_interval()
    {
        var (pacer, clock) = Create(jitterMilliseconds: 350);
        using var _ = pacer;

        await pacer.SendAsync(Respond(HttpStatusCode.OK), TestContext.Current.CancellationToken);
        await pacer.SendAsync(Respond(HttpStatusCode.OK), TestContext.Current.CancellationToken);

        clock.Read().ShouldBe(TimeSpan.FromMilliseconds(1350));
    }

    [Fact]
    public async Task Waits_as_long_as_the_portal_asked_after_a_429()
    {
        var (pacer, clock) = Create();
        using var _ = pacer;
        using var tooMany = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        tooMany.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(10));

        await pacer.SendAsync(_ => Task.FromResult(tooMany), TestContext.Current.CancellationToken);
        await pacer.SendAsync(Respond(HttpStatusCode.OK), TestContext.Current.CancellationToken);

        clock.Read().ShouldBe(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Waits_five_seconds_after_a_429_without_a_header()
    {
        var (pacer, clock) = Create();
        using var _ = pacer;

        await pacer.SendAsync(Respond(HttpStatusCode.TooManyRequests), TestContext.Current.CancellationToken);
        await pacer.SendAsync(Respond(HttpStatusCode.OK), TestContext.Current.CancellationToken);

        clock.Read().ShouldBe(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Paces_two_downloads_of_one_run()
    {
        var (pacer, clock) = Create();
        using var _ = pacer;

        await pacer.DelayBetweenDownloadsAsync(TestContext.Current.CancellationToken);

        clock.Read().ShouldBe(TimeSpan.FromSeconds(1));
    }
}
