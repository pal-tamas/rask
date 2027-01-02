namespace Rask.Wasm.Tests.Hosting;

// The pass reads the commit's time, not the day it runs: the same commit then writes the same bytes on any day. Serialised
// with the other prerender tests because the app's clock is process-wide.
[Collection("RaskPrerenderEnvironment")]
public sealed class WasmPrerenderClockTests
{
    private const string CommitTime = "2026-12-11T14:15:11+01:00";

    [Fact]
    public async Task A_pinned_pass_reads_the_commit_time_whatever_the_wall_clock_says()
    {
        using (WasmPrerender.PinClock(CommitTime))
        {
            var first = Clock.Now;
            await Task.Delay(50, TestContext.Current.CancellationToken);
            var later = Clock.Now;

            Assert.Equal(new DateTimeOffset(2026, 12, 11, 13, 15, 11, TimeSpan.Zero), first);
            Assert.Equal(first, later);
            Assert.Equal(new DateOnly(2026, 12, 11), Clock.Today);
        }
    }

    [Fact]
    public void The_commit_time_in_another_offset_is_the_same_moment_and_the_same_day()
    {
        using (WasmPrerender.PinClock("2026-12-11T23:30:00-05:00"))
        {
            // 04:30 UTC the next day: the pass's day is UTC's, not the offset the commit was written in.
            Assert.Equal(new DateTimeOffset(2026, 12, 12, 4, 30, 0, TimeSpan.Zero), Clock.Now);
            Assert.Equal(new DateOnly(2026, 12, 12), Clock.Today);
        }
    }

    [Fact]
    public void A_live_runtime_still_reads_the_real_clock_before_and_after_a_pass()
    {
        var before = DateTimeOffset.UtcNow;
        using (WasmPrerender.PinClock(CommitTime))
        {
        }

        var now = Clock.Now;
        Assert.InRange(now, before, DateTimeOffset.UtcNow);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("none")]
    public void Without_a_commit_time_the_pass_keeps_the_real_clock(string? raw)
    {
        var before = DateTimeOffset.UtcNow;
        using (WasmPrerender.PinClock(raw))
        {
            Assert.InRange(Clock.Now, before, DateTimeOffset.UtcNow);
        }
    }

    [Fact]
    public void A_commit_time_that_is_not_a_moment_fails_the_pass_saying_so()
    {
        var error = Assert.Throws<InvalidOperationException>(() => WasmPrerender.PinClock("fatal: not a git repository"));

        Assert.Contains("RASK_PRERENDER_CLOCK", error.Message, StringComparison.Ordinal);
    }
}
