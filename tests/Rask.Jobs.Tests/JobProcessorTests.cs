using Microsoft.EntityFrameworkCore;

namespace Rask.Jobs.Tests;

public sealed class JobProcessorTests
{
    [Fact]
    public async Task Enqueue_runs_the_handler_and_marks_the_job_processed()
    {
        await using var h = new JobsHarness();
        await h.Queue.Enqueue(new RecordJob("hello"), TestContext.Current.CancellationToken);

        await h.Processor.StartAsync(CancellationToken.None);
        try
        {
            await h.WaitUntilAsync(async () =>
            {
                await using var db = h.NewContext();
                return await db.Set<Job>().AnyAsync(j => j.ProcessedAt != null);
            });
        }
        finally
        {
            await h.Processor.StopAsync(CancellationToken.None);
        }

        Assert.Contains("hello", h.Recorder.Values);
        Assert.NotNull((await h.SingleJobAsync()).ProcessedAt);
    }

    [Fact]
    public async Task A_job_in_a_keyword_namespace_is_delivered_not_dead_lettered()
    {
        await using var h = new JobsHarness();
        await h.Queue.Enqueue(new @event.KeywordJob("kw"), TestContext.Current.CancellationToken);

        await h.Processor.StartAsync(CancellationToken.None);
        try
        {
            await h.WaitUntilAsync(async () =>
            {
                await using var db = h.NewContext();
                return await db.Set<Job>().AnyAsync(j => j.ProcessedAt != null);
            });
        }
        finally
        {
            await h.Processor.StopAsync(CancellationToken.None);
        }

        var job = await h.SingleJobAsync();
        // Delivered — and, the load-bearing half, delivered without a failed attempt. A key miss doesn't
        // throw: it records "No registered job type '...'" and retries until MaxAttempts, so asserting
        // only on ProcessedAt would miss the bug entirely.
        Assert.NotNull(job.ProcessedAt);
        Assert.Null(job.Error);
        Assert.Equal(1, job.Attempts); // attempts *started* — one claim, no failure (see Job.Attempts)
        Assert.DoesNotContain('@', job.Type); // stored as the runtime name, unescaped
        Assert.Contains("kw", h.Recorder.Values); // the handler really ran
    }

    [Fact]
    public async Task A_scheduled_job_does_not_run_before_its_run_at()
    {
        await using var h = new JobsHarness();
        await h.Queue.Enqueue(new RecordJob("later"), TestContext.Current.CancellationToken).In(TimeSpan.FromHours(1));

        await h.Processor.StartAsync(CancellationToken.None);
        try
        {
            await Task.Delay(250, TestContext.Current.CancellationToken); // several poll ticks at the current (frozen) time
            Assert.DoesNotContain("later", h.Recorder.Values); // not due yet

            h.Clock.Advance(TimeSpan.FromHours(1));
            await h.WaitUntilAsync(() => Task.FromResult(h.Recorder.Values.Contains("later")));
        }
        finally
        {
            await h.Processor.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task A_failing_job_retries_with_backoff_and_dead_letters_at_max_attempts()
    {
        await using var h = new JobsHarness(o =>
        {
            o.MaxAttempts = 3;
            o.BaseRetryDelay = TimeSpan.FromMinutes(1);
        });
        await h.Queue.Enqueue(new FailingJob(), TestContext.Current.CancellationToken);

        await h.Processor.StartAsync(CancellationToken.None);
        try
        {
            // Wait on the attempt *finishing*, not on Attempts: the claim increments Attempts before the
            // job runs, so `Attempts >= 1` is already true while it is still in flight — advancing the
            // clock then would race the failure that sets the next RunAt.
            await h.WaitUntilAsync(async () => await h.FinishedAttemptsAsync() >= 1);

            // Frozen clock ⇒ the backed-off retry isn't due; advancing time triggers each next attempt.
            h.Clock.Advance(TimeSpan.FromMinutes(5));
            await h.WaitUntilAsync(async () => await h.FinishedAttemptsAsync() >= 2);

            h.Clock.Advance(TimeSpan.FromMinutes(5));
            await h.WaitUntilAsync(async () => await h.FinishedAttemptsAsync() >= 3);

            // Dead-lettered at MaxAttempts: further time passing does not attempt it again.
            h.Clock.Advance(TimeSpan.FromHours(1));
            await Task.Delay(250, TestContext.Current.CancellationToken);
        }
        finally
        {
            await h.Processor.StopAsync(CancellationToken.None);
        }

        var job = await h.SingleJobAsync();
        Assert.Equal(3, job.Attempts);
        Assert.Null(job.ProcessedAt);
        Assert.NotNull(job.Error);
    }

    [Fact]
    public async Task A_payload_that_no_longer_reads_fails_its_attempt_and_its_lane_goes_on()
    {
        await using var h = new JobsHarness(o => o.MaxAttempts = 1);
        await h.Queue.Enqueue(new RecordJob("broken"), TestContext.Current.CancellationToken);
        await h.Queue.Enqueue(new RecordJob("after"), TestContext.Current.CancellationToken);
        await using (var db = h.NewContext())
        {
            await db.Set<Job>()
                .Where(j => j.Payload.Contains("broken"))
                .ExecuteUpdateAsync(s => s.SetProperty(j => j.Payload, "{not json"), TestContext.Current.CancellationToken);
        }

        await h.Processor.StartAsync(CancellationToken.None);
        try
        {
            await h.WaitUntilAsync(() => Task.FromResult(h.Recorder.Values.Contains("after")));
        }
        finally
        {
            await h.Processor.StopAsync(CancellationToken.None);
        }

        await using var check = h.NewContext();
        var broken = await check.Set<Job>().AsNoTracking().SingleAsync(j => j.Payload == "{not json", TestContext.Current.CancellationToken);
        Assert.Null(broken.ProcessedAt);
        Assert.Null(broken.ClaimToken); // let go, not renewed until a shutdown hands it back
        Assert.Equal(1, broken.Attempts); // its failed attempt stays counted: dead-lettered at MaxAttempts
        Assert.Contains("does not read", broken.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_recurring_job_enqueues_once_per_interval()
    {
        await using var h = new JobsHarness(o =>
            o.Run(() => new TickJob()).Named("tick").Every(TimeSpan.FromHours(1)).RunOnFirstStart());

        await h.Processor.StartAsync(CancellationToken.None);
        try
        {
            await h.WaitUntilAsync(() => Task.FromResult(h.Recorder.Ticks >= 1)); // due immediately
            await Task.Delay(250, TestContext.Current.CancellationToken);
            Assert.Equal(1, h.Recorder.Ticks); // not due again within the interval

            h.Clock.Advance(TimeSpan.FromHours(1));
            await h.WaitUntilAsync(() => Task.FromResult(h.Recorder.Ticks >= 2));
        }
        finally
        {
            await h.Processor.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task A_restart_within_the_interval_does_not_re_enqueue_a_recurring_job()
    {
        await using var first = new JobsHarness(o =>
            o.Run(() => new TickJob()).Named("tick").Every(TimeSpan.FromHours(1)).RunOnFirstStart());

        await first.Processor.StartAsync(CancellationToken.None);
        await first.WaitUntilAsync(() => Task.FromResult(first.Recorder.Ticks >= 1));
        await first.Processor.StopAsync(CancellationToken.None);

        // "Restart": a fresh processor over the SAME database at the same (still-within-interval) time.
        await using var restarted = new JobsHarness(
            o => o.Run(() => new TickJob()).Named("tick").Every(TimeSpan.FromHours(1)).RunOnFirstStart(),
            start: first.Clock.GetUtcNow(),
            connectionString: first.ConnectionString);

        await restarted.Processor.StartAsync(CancellationToken.None);
        try
        {
            await Task.Delay(300, TestContext.Current.CancellationToken);
            Assert.Equal(0, restarted.Recorder.Ticks);      // durable state ⇒ not due
            Assert.Equal(1, await restarted.CountJobsAsync()); // still just the first enqueue
        }
        finally
        {
            await restarted.Processor.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task A_lane_whose_outcome_cannot_be_written_lets_its_claim_go_and_the_job_runs_again_once_the_lease_is_out()
    {
        await using var h = new JobsHarness();
        // The outcome's write — the only UPDATE read back through the jobs' contexts — fails once the handler has run.
        h.Commands.Fail = sql => sql.StartsWith("UPDATE", StringComparison.Ordinal) && h.Recorder.Values.Count == 1;
        await h.Queue.Enqueue(new RecordJob("a"), TestContext.Current.CancellationToken);
        await h.Processor.StartAsync(CancellationToken.None);
        try
        {
            await h.Logged("Job processing cycle failed; retrying on the next poll.");
            var id = await h.IdOf("a");
            Assert.Null((await h.Row(id))!.ProcessedAt);

            h.Commands.Fail = null;
            h.Clock.Advance(new JobsOptions().LeaseDuration + TimeSpan.FromSeconds(1));
            var row = await h.Processed(id);

            Assert.Equal(["a", "a"], h.Recorder.Values);
            Assert.Equal(2, row.Attempts);
            Assert.Null(row.Error);
        }
        finally
        {
            h.Commands.Fail = null;
            await h.Processor.StopAsync(CancellationToken.None);
        }
    }
}
