using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data;
using Rask.TestSupport;
using Rask.Values;

namespace Rask.Background.Tests;

/// <summary>
///     A job that ran is kept a week and then pruned by <c>Job</c>'s own <c>b.Prune(…)</c>: the rows the processor's hourly
///     purge deleted before, on the schedule every prune has by default, and a dead letter never.
/// </summary>
public sealed class JobRetentionTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly InMemorySqlite _db = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task The_prune_deletes_the_jobs_that_ran_over_a_week_ago_and_keeps_the_rest_as_the_purge_did()
    {
        using var clock = AmbientClock.Use(new ManualClock(Noon));
        await using var database = await TestDatabase.Start<PruneContext>(o => o.UseSqlite(_db.ConnectionString), cancellationToken: Ct);
        var old = Ran("old", Noon.AddDays(-8));
        var recent = Ran("recent", Noon.AddDays(-6));
        var pending = Job.For("pending", "{}", Timestamp.At(Noon.AddDays(-30)));
        var dead = Job.For("dead", "{}", Timestamp.At(Noon.AddDays(-30)));
        dead.Failed("boom", Timestamp.At(Noon.AddDays(-29)));
        database.Context.AddRange(old, recent, pending, dead);
        await database.Context.SaveChangesAsync(Ct);

        var prune = Declared();
        var deleted = await prune.Run(null, Ct);

        Assert.Equal((1, TimeSpan.FromDays(7)), (deleted, prune.Keep));
        Assert.Equal(["dead", "pending", "recent"], await database.Context.Set<Job>().Select(j => j.Type).Order().ToListAsync(Ct));
    }

    [Fact]
    public async Task The_jobs_prune_runs_daily_at_three_and_keeps_a_week_unless_configured()
    {
        await using var app = App(o => o.Prune["Job"].Keep = TimeSpan.FromDays(2));

        await app.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<PruneSchedules<PruneContext>>().Single().StartAsync(Ct);

        var prune = app.GetRequiredService<JobsOptions>().RecurringJobs.Single(r => r.Name == "Prune:Job");
        Assert.Equal("daily at 03:00", prune.Schedule!.ToString());
        Assert.Equal(TimeSpan.FromDays(2), prune.Keep);
    }

    private static Job Ran(string type, DateTimeOffset at)
    {
        var job = Job.For(type, "{}", Timestamp.At(at));
        job.Completed(Timestamp.At(at));
        return job;
    }

    private static PruneDeclaration Declared() =>
        new PruneJob(typeof(Job).FullName!).Declared() ?? throw new InvalidOperationException("Job declares no prune.");

    private ServiceProvider App(Action<JobsOptions> configure)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRaskCqrs();
        services.AddRaskData<PruneContext>();
        services.AddDbContextFactory<PruneContext>(o => o.UseSqlite(_db.ConnectionString));
        services.AddRaskJobs<PruneContext>(configure);
        return services.BuildServiceProvider();
    }
}
