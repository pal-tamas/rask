using Rask.Server.Forms;
using Rask.Tests.Shared;

namespace Rask.Server.Tests.Forms;

/// <summary>The pages refused forms were answered with: a few, for a few seconds, none of them long.</summary>
public sealed class KeptPagesTests
{
    private readonly ManualClock _clock = new(holdTimers: true);
    private int _over;

    private static KeptPage Page(int chars = 10) => new(422, new string('x', chars), "session");

    [Fact]
    public void One_is_there_for_ten_seconds_and_gone_after_them()
    {
        var turn = new UsedStamps.Turn();
        new KeptPages(_clock).Keep(turn, Page(), () => _over++);

        _clock.Advance(KeptPages.For - TimeSpan.FromMilliseconds(1));
        Assert.NotNull(turn.Page);
        _clock.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Null(turn.Page);
        Assert.Equal(1, _over);
    }

    [Fact]
    public void The_oldest_goes_when_there_are_too_many_and_is_told_once()
    {
        var pages = new KeptPages(_clock);
        UsedStamps.Turn[] turns = [.. Enumerable.Range(0, KeptPages.Most + 1).Select(static _ => new UsedStamps.Turn())];
        foreach (var turn in turns)
        {
            pages.Keep(turn, Page(), () => _over++);
        }

        Assert.Null(turns[0].Page);
        Assert.All(turns[1..], static turn => Assert.NotNull(turn.Page));
        Assert.Equal(1, _over);
        _clock.Advance(KeptPages.For);
        Assert.Equal(turns.Length, _over);
    }

    [Fact]
    public void One_that_is_too_long_is_not_kept()
    {
        var turn = new UsedStamps.Turn();
        new KeptPages(_clock).Keep(turn, Page(KeptPages.MostChars + 1), () => _over++);

        Assert.Null(turn.Page);
        Assert.Equal(1, _over);
    }
}
