using Rask.Server.Forms;
using Rask.Tests.Shared;

namespace Rask.Server.Tests.Forms;

/// <summary>A form posted twice runs once on a host.</summary>
public sealed class UsedStampsTests
{
    private readonly ManualClock _clock = new();
    private int _forgotten;

    private UsedStamps Used(int most = 100) => new(_clock, TimeSpan.FromHours(1), () => _forgotten++, most);

    [Fact]
    public async Task Of_many_posts_at_the_same_moment_one_is_the_first_and_the_others_are_given_its_answer()
    {
        var used = Used();
        var once = Guid.NewGuid();
        using var together = new Barrier(16);

        var turns = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Factory.StartNew(
            () =>
            {
                together.SignalAndWait();
                return used.Begin(once);
            },
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)));

        var first = Assert.Single(turns, static turn => turn.IsFirst);
        Assert.All(turns, turn => Assert.Same(first.Turn, turn.Turn));
        Assert.False(first.Turn.Answer.IsCompleted);
        first.Turn.Done("/invoices/42");
        Assert.All(await Task.WhenAll(turns.Select(static turn => turn.Turn.Answer)), static sentTo => Assert.Equal("/invoices/42", sentTo));
    }

    [Fact]
    public void One_that_has_begun_stays_used_until_it_could_not_be_posted_any_more()
    {
        var used = Used();
        var once = Guid.NewGuid();
        Assert.True(used.Begin(once).IsFirst);

        _clock.Advance(TimeSpan.FromMinutes(59));
        Assert.False(used.Begin(once).IsFirst);
        _clock.Advance(TimeSpan.FromMinutes(1));

        Assert.True(used.Begin(once).IsFirst);
        Assert.Equal(0, _forgotten);
    }

    [Fact]
    public void The_oldest_goes_once_it_is_full_and_the_host_is_told()
    {
        var used = Used(most: 2);
        Guid[] stamps = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];

        foreach (var stamp in stamps)
        {
            Assert.True(used.Begin(stamp).IsFirst);
        }

        Assert.Equal(1, _forgotten);
        Assert.False(used.Begin(stamps[1]).IsFirst);
        Assert.False(used.Begin(stamps[2]).IsFirst);
        Assert.True(used.Begin(stamps[0]).IsFirst);
    }
}
