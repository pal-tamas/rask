using Microsoft.Extensions.DependencyInjection;

namespace Rask.Jobs.Tests;

/// <summary>A job no handler takes: the build registers its type, and nothing runs it.</summary>
public sealed record OrphanJob(string Tag) : IJob;

/// <summary>
///     A job stands alone: the build registers each <see cref="IJobHandler{TJob}" /> with <see cref="JobRegistry" />, and the
///     processor runs a job through it — no dispatcher, no pipeline, no reflection.
/// </summary>
public sealed class JobRegistryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_job_runs_in_an_app_with_no_dispatcher()
    {
        await using var h = new JobsHarness(dispatcher: false);
        await h.Queue.Enqueue(new JobHandlerJob("alone"), Ct);

        await h.RunUntilAsync(() => h.Recorder.Values.Count == 1);

        Assert.Null(h.Find<IEvents>());
        Assert.Equal(["alone"], h.Recorder.Values);
    }

    [Fact]
    public async Task A_job_that_answers_hands_its_answer_back_with_no_dispatcher()
    {
        await using var h = new JobsHarness(dispatcher: false);
        await h.Processor.StartAsync(CancellationToken.None);

        PrinterTotal total;
        try
        {
            total = await h.Queue.Run(new ReadTotal("p1", 2, 3), Ct);
        }
        finally
        {
            await h.Processor.StopAsync(CancellationToken.None);
        }

        Assert.Equal(new PrinterTotal(5, "p1"), total);
    }

    [Fact]
    public void Every_handler_the_build_found_is_in_the_container()
    {
        var services = new ServiceCollection();

        services.AddRaskJobs<JobsDbContext>();

        var added = Assert.Single(services, d => d.ServiceType == typeof(IJobHandler<JobHandlerJob>));
        Assert.Equal(typeof(JobHandlerJobHandler), added.ImplementationType);
        Assert.Equal(ServiceLifetime.Transient, added.Lifetime);
    }

    [Fact]
    public void A_handler_the_app_registered_for_a_job_is_kept()
    {
        var services = new ServiceCollection();
        services.AddScoped<IJobHandler<JobHandlerJob>, JobHandlerJobHandler>();

        services.AddRaskJobs<JobsDbContext>();

        var kept = Assert.Single(services, d => d.ServiceType == typeof(IJobHandler<JobHandlerJob>));
        Assert.Equal(ServiceLifetime.Scoped, kept.Lifetime);
    }

    [Fact]
    public async Task A_job_no_handler_takes_fails_naming_the_handler_to_write()
    {
        await using var h = new JobsHarness(o => o.MaxAttempts = 1);
        await h.Queue.Enqueue(new OrphanJob("lost"), Ct);

        await h.Processor.StartAsync(CancellationToken.None);
        try
        {
            await h.WaitUntilAsync(async () => (await h.SingleJobAsync()).Error is not null);
        }
        finally
        {
            await h.Processor.StopAsync(CancellationToken.None);
        }

        var job = await h.SingleJobAsync();
        Assert.Contains("IJobHandler<OrphanJob>", job.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void One_handler_type_has_one_registration_so_an_unchanged_refresh_installs_nothing()
    {
        var first = JobRegistry.Handler<JobHandlerJob, JobHandlerJobHandler>();

        var second = JobRegistry.Handler<JobHandlerJob, JobHandlerJobHandler>();

        Assert.Same(first, second);
    }

    [Fact]
    public void Replacing_one_group_leaves_the_generated_handlers_alone()
    {
        var mine = new object();
        JobRegistry.Replace(mine, [JobRegistry.Handler<ReadTotal, PrinterTotal, ReadTotalHandler>()]);

        JobRegistry.Replace(mine, []);

        Assert.Equal(typeof(ReadTotalHandler), JobRegistry.HandlerOf(typeof(ReadTotal)));
        Assert.Equal(typeof(JobHandlerJobHandler), JobRegistry.HandlerOf(typeof(JobHandlerJob)));
    }

    [Fact]
    public void A_job_no_handler_takes_has_no_registration()
    {
        var job = typeof(OrphanJob);

        var registration = JobRegistry.Find(job);

        Assert.Null(registration);
    }

    [Fact]
    public async Task Running_a_job_no_handler_takes_fails_naming_the_handler_to_write()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => JobRegistry.Run(new OrphanJob("x"), services, Ct));

        Assert.Contains("IJobHandler<OrphanJob>", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_handler_nothing_added_to_the_container_is_built_in_the_jobs_scope()
    {
        var recorder = new Recorder();
        await using var services = new ServiceCollection().AddSingleton(recorder).BuildServiceProvider();

        var answer = await JobRegistry.Run(new JobHandlerJob("built"), services, Ct);

        Assert.Null(answer);
        Assert.Equal(["built"], recorder.Values);
    }

    [Fact]
    public async Task A_job_that_answers_keeps_its_answer_as_json()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();

        var answer = await JobRegistry.Run(new ReadTotal("p2", 4, 5), services, Ct);

        Assert.Equal("""{"litres":9,"printer":"p2"}""", answer);
    }
}
