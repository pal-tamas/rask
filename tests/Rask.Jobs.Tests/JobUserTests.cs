using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.Jobs.Tests;

/// <summary>
/// A job runs for the user who enqueued it: the row records the user in flight, and the processor
/// re-enters it before the handler runs — later, on another thread, with nobody signed in.
/// </summary>
public sealed class JobUserTests
{
    [Fact]
    public async Task A_handler_runs_as_the_user_who_enqueued_it_and_an_anonymous_job_as_nobody()
    {
        var alice = Guid.NewGuid();
        await using var h = new JobsHarness();

        using (Current.UseUser(alice))
        {
            await h.Queue.Enqueue(new WhoAmIJob("alice"), TestContext.Current.CancellationToken);
        }
        await h.Queue.Enqueue(new WhoAmIJob("anon"), TestContext.Current.CancellationToken);

        // Started under somebody else, to prove the processor does not leak its own flow's user into a job
        // that recorded nobody.
        using (Current.UseUser(Guid.NewGuid()))
        {
            await h.RunUntilAsync(() => h.Recorder.Values.Count == 2);
        }

        Assert.Contains($"alice:{alice}", h.Recorder.Values);
        Assert.Contains("anon:nobody", h.Recorder.Values);
    }

    [Fact]
    public async Task A_scheduled_run_is_enqueued_for_nobody_whoever_is_signed_in_where_the_processor_ticks()
    {
        await using var h = new JobsHarness(o =>
            o.Run(() => new WhoAmIJob("tick")).Named("tick").Every(TimeSpan.FromHours(1)).RunOnFirstStart());

        // A schedule belongs to the app: started under a user and a principal, the tick still records nobody.
        using (Current.UseUser(Guid.NewGuid()))
        using (Current.UsePrincipal(new ClaimsPrincipal(new ClaimsIdentity(
                   [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, "admin")], "Test"))))
        {
            await h.RunUntilAsync(() => h.Recorder.Values.Count == 1);
        }

        var row = await h.SingleJobAsync();
        Assert.Equal("tick:nobody", Assert.Single(h.Recorder.Values));
        Assert.Equal((null, null, null), (row.UserId, row.TenantId, row.UserClaims));
    }

    [Fact]
    public async Task A_database_without_the_user_column_says_which_commands_to_run()
    {
        await using var h = new JobsHarness();
        // The table as it looked before this change: everything but UserId.
        await using (var db = h.NewContext())
        {
            await db.Database.ExecuteSqlRawAsync("DROP INDEX IF EXISTS IX_Job_UserId_ProcessedAt;", cancellationToken: TestContext.Current.CancellationToken);
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE Job DROP COLUMN UserId;", cancellationToken: TestContext.Current.CancellationToken);

            // A pending row, written the way the old package wrote it. An empty queue never loads a row — the
            // claim selects ids only — so it is loading one that fails, every poll, swallowed.
            await db.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO Job (Id, Type, Payload, RunAt, Attempts, CreatedAt, UpdatedAt)
                VALUES ('019AC4F0-5A00-7000-8000-000000000001', 'x', 'null', '2020-01-01 00:00:00', 0, '2020-01-01 00:00:00', '2020-01-01 00:00:00');
                """, cancellationToken: TestContext.Current.CancellationToken);
        }

        await h.Processor.StartAsync(CancellationToken.None);
        try
        {
            await h.WaitUntilAsync(() => Task.FromResult(
                h.Logs.Any(l => l.Contains("rask db add AddJobUser", StringComparison.Ordinal))));
        }
        finally
        {
            await h.Processor.StopAsync(CancellationToken.None);
        }

        Assert.DoesNotContain(
            h.Logs,
            l => l.Contains("Job processing cycle failed", StringComparison.Ordinal));
    }
}
