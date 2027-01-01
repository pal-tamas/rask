using Rask.Core.Querying;

namespace Rask.Core.Tests.Querying;

/// <summary>
///     Two pages that ask for an outdated result at once share one read, whichever is first and however fast it lands.
/// </summary>
public sealed class SharedResultReadOnceTests
{
    // Asked whether it is kept and then, apart, for the read on its way, a page could be passed between the two by the other
    // page's whole read, and read again what was up to date. Enough rounds for the two to meet there; one read a round holds
    // in every order they can run in, so a round never fails by timing.
    [Fact]
    public async Task Two_pages_asking_at_once_after_a_save_read_once()
    {
        const int Rounds = 50_000;
        using var clock = AmbientClock.Use(new ManualClock(DateTimeOffset.UnixEpoch));
        var token = TestContext.Current.CancellationToken;
        var result = new SharedResult();
        var reads = 0;
        using var together = new Barrier(2, barrier =>
        {
            // Every second meeting ends a round: a save lands before the next.
            if (barrier.CurrentPhaseNumber % 2 == 1)
            {
                result.Outdate(DateTimeOffset.UnixEpoch);
            }
        });

        async Task Page()
        {
            for (var round = 0; round < Rounds; round++)
            {
                together.SignalAndWait(token);
                await result.Get(_ => Task.FromResult<object?>(Interlocked.Increment(ref reads)), again: false, token);
                together.SignalAndWait(token);
            }
        }

        await Task.WhenAll(Task.Run(Page, token), Task.Run(Page, token));

        Assert.Equal(Rounds, reads);
    }

    // A write no process here hears of, raw SQL or the container before a deploy, leaves what is kept old: a minute at most.
    [Fact]
    public async Task What_is_kept_is_read_again_by_a_page_that_opens_a_minute_later()
    {
        var clock = new ManualClock(DateTimeOffset.UnixEpoch);
        using var ambient = AmbientClock.Use(clock);
        var (result, reads) = (new SharedResult(), 0);
        Task<object?> Read(CancellationToken _) => Task.FromResult<object?>(++reads);

        await result.Get(Read, again: false, TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromSeconds(59));
        var kept = await result.Get(Read, again: false, TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromSeconds(1));
        var fresh = await result.Get(Read, again: false, TestContext.Current.CancellationToken);

        Assert.Equal((1, 2), ((int)kept.Value!, (int)fresh.Value!));
    }
}
