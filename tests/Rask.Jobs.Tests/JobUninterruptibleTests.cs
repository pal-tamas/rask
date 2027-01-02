using Microsoft.EntityFrameworkCore;

namespace Rask.Jobs.Tests;

/// <summary>
/// <c>Jobs.Enqueue(job).Uninterruptible()</c> marks work a deploy must not cut, and <see cref="IUninterruptibleWork" /> reads
/// what of it runs now — what <c>dotnet App.dll rask jobs busy</c> answers <c>rask deploy</c>.
/// </summary>
public sealed class JobUninterruptibleTests
{
    [Fact]
    public async Task An_uninterruptible_enqueue_marks_its_row_and_the_next_plain_one_is_not_marked()
    {
        await using var h = new JobsHarness();

        await h.Queue.Enqueue(new RecordJob("program"), TestContext.Current.CancellationToken).InLane("printer-7").Uninterruptible();
        await h.Queue.Enqueue(new RecordJob("status"), TestContext.Current.CancellationToken).InLane("printer-8");

        await using var db = h.NewContext();
        var marks = await db.Set<Job>().OrderBy(j => j.Lane).Select(j => j.Uninterruptible).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal([true, false], marks);
    }

    [Fact]
    public async Task Only_a_claimed_uninterruptible_job_is_running_work()
    {
        await using var h = new JobsHarness();
        await h.Queue.Enqueue(new RecordJob("program"), TestContext.Current.CancellationToken).InLane("printer-7").Uninterruptible();
        await h.Queue.Enqueue(new RecordJob("status"), TestContext.Current.CancellationToken).InLane("printer-8");
        var work = h.Get<IUninterruptibleWork>();
        var waiting = await work.Running(TestContext.Current.CancellationToken);

        await using (var db = h.NewContext())
        {
            Assert.Equal(2, (await h.Jobs.ClaimAsync(db, h.Clock.GetUtcNow().UtcDateTime, TestContext.Current.CancellationToken)).Count);
        }

        var running = await work.Running(TestContext.Current.CancellationToken);
        Assert.Empty(waiting);
        var run = Assert.Single(running);
        Assert.Equal("printer-7", run.Lane);
        Assert.NotNull(run.StartedAt);
    }

    [Fact]
    public async Task A_claim_whose_lease_ran_out_is_no_longer_running_work()
    {
        await using var h = new JobsHarness();
        await h.Queue.Enqueue(new RecordJob("program"), TestContext.Current.CancellationToken).InLane("printer-7").Uninterruptible();
        await using (var db = h.NewContext())
        {
            await h.Jobs.ClaimAsync(db, h.Clock.GetUtcNow().UtcDateTime, TestContext.Current.CancellationToken);
        }

        h.Clock.Advance(TimeSpan.FromMinutes(6)); // past the five-minute lease nobody renewed: its host is gone

        Assert.Empty(await h.Get<IUninterruptibleWork>().Running(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_finished_uninterruptible_job_is_no_longer_running_work()
    {
        await using var h = new JobsHarness();
        await h.Queue.Enqueue(new RecordJob("program"), TestContext.Current.CancellationToken).InLane("printer-7").Uninterruptible();

        await h.Processor.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            await h.WaitUntilAsync(async () => (await h.SingleJobAsync()).ProcessedAt is not null);
        }
        finally
        {
            await h.Processor.StopAsync(CancellationToken.None);
        }

        Assert.Empty(await h.Get<IUninterruptibleWork>().Running(TestContext.Current.CancellationToken));
    }
}
