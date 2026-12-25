using Microsoft.EntityFrameworkCore;
using Rask.Values;

namespace Rask.Jobs.Tests;

/// <summary>
/// Leased claiming: what stops two processor instances running the same job.
/// </summary>
/// <remarks>
/// Deliberately <b>not</b> a race. Two harnesses share one SQLite file, but the interleaving is produced by
/// calling <c>ClaimAsync</c> in a chosen order rather than by starting two background services and hoping.
/// A stress test wearing a unit test's clothes proves nothing on the run where the timing happens to work;
/// these fail every time if the claim is wrong. The one genuine race lives in
/// <see cref="JobProcessorConcurrencyTests"/>.
/// </remarks>
public sealed class JobLeaseTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Two instances over one database, each with its own clock started together.</summary>
    private static (JobsHarness A, JobsHarness B) Pair(Action<JobsOptions>? configure = null)
    {
        var a = new JobsHarness(configure, Start);
        var b = new JobsHarness(configure, Start, a.ConnectionString);
        return (a, b);
    }

    private static Task<List<Job>> ClaimAsync(JobsHarness h)
    {
        var db = h.NewContext();
        return h.Jobs.ClaimAsync(db, h.Clock.GetUtcNow().UtcDateTime, CancellationToken.None);
    }

    [Fact]
    public async Task Two_instances_claim_disjoint_batches()
    {
        var (a, b) = Pair();
        await using var _ = a;
        await using var __ = b;
        for (var i = 0; i < 6; i++)
        {
            await a.Queue.Enqueue(new RecordJob("x"), TestContext.Current.CancellationToken);
        }

        var first = await ClaimAsync(a);
        var second = await ClaimAsync(b);

        // The whole point: the second instance finds nothing left to take.
        Assert.Equal(6, first.Count);
        Assert.Empty(second);
    }

    [Fact]
    public async Task An_instance_whose_rows_were_claimed_between_its_look_and_its_update_takes_nothing()
    {
        var (a, b) = Pair();
        await using var _ = a;
        await using var __ = b;
        await a.Queue.Enqueue(new RecordJob("x"), TestContext.Current.CancellationToken);
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        b.Commands.HoldWrite = text =>
        {
            if (!text.TrimStart().StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            reached.TrySetResult();
            return release.Task;
        };
        var losing = ClaimAsync(b);
        await reached.Task;

        var winning = await ClaimAsync(a);
        release.SetResult();
        var lost = await losing;

        Assert.Single(winning);
        Assert.Empty(lost);
    }

    [Fact]
    public async Task A_second_instance_claims_what_the_first_left()
    {
        var (a, b) = Pair(o => o.BatchSize = 3);
        await using var _ = a;
        await using var __ = b;
        for (var i = 0; i < 6; i++)
        {
            await a.Queue.Enqueue(new RecordJob("x"), TestContext.Current.CancellationToken);
        }

        var first = await ClaimAsync(a);
        var second = await ClaimAsync(b);

        Assert.Equal(3, first.Count);
        Assert.Equal(3, second.Count);
        Assert.Empty(first.Select(j => j.Id).Intersect(second.Select(j => j.Id)));
        Assert.Equal(6, first.Concat(second).Select(j => j.Id).Distinct().Count());
    }

    [Fact]
    public async Task An_expired_lease_is_reclaimed_without_a_sweeper()
    {
        // The reason the claim tests lease expiry rather than "is the token null": an instance that dies
        // never clears its token, so a null test would hide this work forever.
        var (a, b) = Pair(o => o.LeaseDuration = TimeSpan.FromMinutes(5));
        await using var _ = a;
        await using var __ = b;
        await a.Queue.Enqueue(new RecordJob("x"), TestContext.Current.CancellationToken);

        var first = await ClaimAsync(a);
        Assert.Single(first);

        // a "dies" holding the row — nothing releases it.
        Assert.Empty(await ClaimAsync(b));

        b.Clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));
        var reclaimed = await ClaimAsync(b);

        Assert.Single(reclaimed);
        Assert.Equal(first[0].Id, reclaimed[0].Id);
        Assert.Equal(2, reclaimed[0].Attempts); // the crashed attempt still counted
    }

    [Fact]
    public async Task A_crash_loop_dead_letters_instead_of_retrying_forever()
    {
        // Attempts is incremented by the claim, so a job that takes the process down with it every time
        // still reaches MaxAttempts. Counting only *failures* would retry it forever.
        var (a, b) = Pair(o =>
        {
            o.MaxAttempts = 3;
            o.LeaseDuration = TimeSpan.FromMinutes(1);
        });
        await using var _ = a;
        await using var __ = b;
        await a.Queue.Enqueue(new RecordJob("x"), TestContext.Current.CancellationToken);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            Assert.Single(await ClaimAsync(a));  // claimed, then "crashed" — never completed, never released
            a.Clock.Advance(TimeSpan.FromMinutes(2));
        }

        Assert.Empty(await ClaimAsync(a));

        await using var db = a.NewContext();
        var job = await db.Set<Job>().SingleAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(3, job.Attempts);
        Assert.Null(job.ProcessedAt);
    }

    [Fact]
    public async Task An_instance_that_lost_its_lease_cannot_stamp_over_the_winner()
    {
        // The IsConcurrencyToken fence. Without it the slow instance would overwrite the outcome of
        // whichever instance actually owns the row now.
        var (a, b) = Pair(o => o.LeaseDuration = TimeSpan.FromMinutes(5));
        await using var _ = a;
        await using var __ = b;
        await a.Queue.Enqueue(new RecordJob("x"), TestContext.Current.CancellationToken);

        await using var slow = a.NewContext();
        var mine = await a.Jobs.ClaimAsync(slow, a.Clock.GetUtcNow().UtcDateTime, CancellationToken.None);
        Assert.Single(mine);

        b.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.Single(await ClaimAsync(b)); // b takes it over

        mine[0].Completed(Timestamp.At(a.Clock.GetUtcNow()));

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => slow.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Stopping_releases_the_lease_immediately()
    {
        // Otherwise a rolling deploy parks a whole batch for the full lease duration.
        var (a, b) = Pair(o => o.LeaseDuration = TimeSpan.FromMinutes(30));
        await using var _ = a;
        await using var __ = b;
        await a.Queue.Enqueue(new RecordJob("x"), TestContext.Current.CancellationToken);

        Assert.Single(await ClaimAsync(a));
        Assert.Empty(await ClaimAsync(b));

        await a.Jobs.StopAsync(CancellationToken.None);

        Assert.Single(await ClaimAsync(b));
    }

    [Fact]
    public async Task Two_instances_do_not_double_enqueue_a_recurring_job()
    {
        // A hazard the drain's lease does nothing about: both instances read the same RecurringJobState,
        // both see it due, and both enqueue. The two LastEnqueuedAt writes then race with nothing to detect
        // the conflict, so neither loses — N× every recurring job, for as long as the app runs.
        await using var a = new JobsHarness(
            o => o.Run(() => new TickJob()).Named("tick").Every(TimeSpan.FromHours(1)).RunOnFirstStart(), Start);
        await using var b = new JobsHarness(
            o => o.Run(() => new TickJob()).Named("tick").Every(TimeSpan.FromHours(1)).RunOnFirstStart(), Start, a.ConnectionString);

        await a.Jobs.EnqueueDueRecurringAsync(CancellationToken.None);
        await b.Jobs.EnqueueDueRecurringAsync(CancellationToken.None);

        Assert.Equal(1, await a.CountJobsAsync());

        // ...and still one per interval on the next tick, not one per instance.
        a.Clock.Advance(TimeSpan.FromHours(1));
        b.Clock.Advance(TimeSpan.FromHours(1));
        await a.Jobs.EnqueueDueRecurringAsync(CancellationToken.None);
        await b.Jobs.EnqueueDueRecurringAsync(CancellationToken.None);

        Assert.Equal(2, await a.CountJobsAsync());
    }

    [Fact]
    public async Task A_recurring_tick_whose_job_was_not_written_is_still_owed()
    {
        await using var h = new JobsHarness(o => o.Run(() => new TickJob()).Named("tick").Every(TimeSpan.FromHours(1)).RunOnFirstStart(), Start);
        await using (var db = h.NewContext())
        {
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER no_job BEFORE INSERT ON Job BEGIN SELECT RAISE(ABORT, 'disk full'); END;",
                cancellationToken: TestContext.Current.CancellationToken);
        }

        await Assert.ThrowsAsync<DbUpdateException>(() => h.Jobs.EnqueueDueRecurringAsync(CancellationToken.None));
        await using (var db = h.NewContext())
        {
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER no_job;", cancellationToken: TestContext.Current.CancellationToken);
        }

        await h.Jobs.EnqueueDueRecurringAsync(CancellationToken.None);

        Assert.Equal(1, await h.CountJobsAsync());
    }

    [Fact]
    public async Task A_new_schedule_waits_for_its_next_occurrence()
    {
        // Deployed at 14:00: the 03:00 run of today has gone by, and the first one is tomorrow's.
        var deployed = new DateTimeOffset(2026, 6, 10, 14, 0, 0, TimeSpan.Zero);
        await using var h = new JobsHarness(o => o.Run(() => new TickJob()).Named("backup").Daily.At(3, 0), deployed);

        await h.Jobs.EnqueueDueRecurringAsync(CancellationToken.None);
        h.Clock.Advance(TimeSpan.FromHours(12)); // 02:00 tomorrow
        await h.Jobs.EnqueueDueRecurringAsync(CancellationToken.None);
        var beforeItsHour = await h.CountJobsAsync();
        h.Clock.Advance(TimeSpan.FromHours(1)); // 03:00
        await h.Jobs.EnqueueDueRecurringAsync(CancellationToken.None);

        Assert.Equal(0, beforeItsHour);
        Assert.Equal(1, await h.CountJobsAsync());
    }

    [Fact]
    public async Task A_new_interval_schedule_first_runs_one_interval_after_it_starts()
    {
        await using var h = new JobsHarness(o => o.Run(() => new TickJob()).Named("tick").Every(TimeSpan.FromHours(1)), Start);

        await h.Jobs.EnqueueDueRecurringAsync(CancellationToken.None);
        var atStart = await h.CountJobsAsync();
        h.Clock.Advance(TimeSpan.FromHours(1));
        await h.Jobs.EnqueueDueRecurringAsync(CancellationToken.None);

        Assert.Equal(0, atStart);
        Assert.Equal(1, await h.CountJobsAsync());
    }

    [Fact]
    public async Task A_schedule_that_runs_on_its_first_start_catches_up_at_once()
    {
        var deployed = new DateTimeOffset(2026, 6, 10, 14, 0, 0, TimeSpan.Zero);
        await using var h = new JobsHarness(
            o => o.Run(() => new TickJob()).Named("backup").Daily.At(3, 0).RunOnFirstStart(), deployed);

        await h.Jobs.EnqueueDueRecurringAsync(CancellationToken.None);

        Assert.Equal(1, await h.CountJobsAsync());
    }

    [Fact]
    public async Task The_first_ever_recurring_tick_is_enqueued_exactly_once()
    {
        // The first tick is the one case with no state row to compare-and-swap against: both instances try
        // to create it and one loses on the primary key. It must not enqueue on the way past — and, the
        // other half, the winner must not be blocked by a NULL comparison that is never true.
        await using var a = new JobsHarness(
            o => o.Run(() => new TickJob()).Named("tick").Every(TimeSpan.FromHours(1)).RunOnFirstStart(), Start);
        await using var b = new JobsHarness(
            o => o.Run(() => new TickJob()).Named("tick").Every(TimeSpan.FromHours(1)).RunOnFirstStart(), Start, a.ConnectionString);

        await a.Jobs.EnqueueDueRecurringAsync(CancellationToken.None);
        await b.Jobs.EnqueueDueRecurringAsync(CancellationToken.None);

        Assert.Equal(1, await a.CountJobsAsync());
    }

    [Fact]
    public async Task A_renewal_extends_the_leases_its_instance_holds_and_no_others()
    {
        // The renewal runs on its own timer; called here in the order a test chooses, so an instance holding nothing
        // renews nothing, and the holder extends its own lease, whenever the timer would have fired.
        var (a, b) = Pair(o => o.LeaseDuration = TimeSpan.FromMinutes(3));
        await using var _ = a;
        await using var __ = b;
        await a.Queue.Enqueue(new RecordJob("held"), TestContext.Current.CancellationToken);
        Assert.Single(await ClaimAsync(a));
        var claimed = await LeaseAsync(a);
        a.Clock.Advance(TimeSpan.FromMinutes(1));
        b.Clock.Advance(TimeSpan.FromMinutes(1));

        await b.Jobs.RenewLeasesOnceAsync();
        var afterOthers = await LeaseAsync(a);
        await a.Jobs.RenewLeasesOnceAsync();
        var afterOwn = await LeaseAsync(a);

        Assert.Equal(claimed, afterOthers);
        Assert.Equal(Timestamp.Create(Start.UtcDateTime.AddMinutes(4)), afterOwn);
    }

    private static async Task<Timestamp?> LeaseAsync(JobsHarness h)
    {
        await using var db = h.NewContext();
        return (await db.Set<Job>().SingleAsync(TestContext.Current.CancellationToken)).ClaimedUntil;
    }

    [Fact]
    public async Task A_claim_leaves_no_lease_on_a_completed_job()
    {
        // A finished job must not sit there looking claimed until its lease runs out.
        await using var h = new JobsHarness();
        await h.Queue.Enqueue(new RecordJob("x"), TestContext.Current.CancellationToken);

        await h.RunUntilAsync(() => h.Recorder.Values.Count > 0);

        await using var db = h.NewContext();
        var job = await db.Set<Job>().SingleAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(job.ProcessedAt);
        Assert.Null(job.ClaimToken);
        Assert.Null(job.ClaimedUntil);
    }
}
