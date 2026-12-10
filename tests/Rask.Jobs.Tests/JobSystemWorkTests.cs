using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data;

namespace Rask.Jobs.Tests;

/// <summary>A job that says whether it runs as the system.</summary>
public sealed record WhoRuns(string Tag) : IJob;

/// <summary>Records <c>Current.IsSystem</c> for the run.</summary>
public sealed class WhoRunsHandler(Recorder recorder) : IJobHandler<WhoRuns>
{
    public Task Handle(WhoRuns job)
    {
        recorder.Add($"{job.Tag}:{(Current.IsSystem ? "system" : "user")}");
        return Task.CompletedTask;
    }
}

/// <summary>A job nobody enqueued — a recurring job, work at startup — is the system's; one a user enqueued is theirs.</summary>
public sealed class JobSystemWorkTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_job_nobody_enqueued_runs_as_the_system_and_a_users_job_does_not()
    {
        var recorder = new Recorder();
        await using var db = await TestDatabase.Start(
            o => o.UseSqlite("Data Source=:memory:"), services: s => s.AddSingleton(recorder), cancellationToken: Ct);
        using var jobs = Jobs.Fake();

        await Jobs.Enqueue(new WhoRuns("nobody's"), Ct);
        using (Current.UseUser(new Guid("5a1d7f0e-2b3c-4d5e-8f90-0000000000aa")))
        {
            await Jobs.Enqueue(new WhoRuns("a user's"), Ct);
        }
        await jobs.Run(Ct);

        Assert.Equal(["nobody's:system", "a user's:user"], recorder.Values);
        Assert.False(Current.IsSystem);
    }
}
