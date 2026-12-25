using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Rask.Jobs.Tests;

/// <summary>
///     The watch's look at the jobs this host runs. A stop that lands during the look is the host's, not a database that
///     failed to answer: it is passed on, and the look stops nothing. The token is cancelled by the test before the look.
/// </summary>
public sealed class JobWatchTests
{
    [Fact]
    public async Task A_look_the_host_stops_is_passed_on_and_stops_no_job()
    {
        await using var h = new JobsHarness();
        await h.Queue.Enqueue(new RecordJob("watched"), TestContext.Current.CancellationToken);
        var id = await h.IdOf("watched");
        JobRun run;
        await using (var db = h.NewContext())
        {
            run = new JobRun(await db.Set<Job>().SingleAsync(j => j.Id == id, TestContext.Current.CancellationToken), h.Clock, CancellationToken.None);
        }
        var watch = new JobWatch<JobsDbContext>(h.Get<IDbContextFactory<JobsDbContext>>(), h.Clock, NullLogger.Instance);
        using var stopping = new CancellationTokenSource();
        await stopping.CancelAsync();

        var looked = await Record.ExceptionAsync(() => watch.Look([run], stopping.Token));

        Assert.IsAssignableFrom<OperationCanceledException>(looked);
        Assert.Null(run.Stopped);
    }
}
