using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data;

namespace Rask.Jobs.Tests;

/// <summary>A round one tenant gets, enqueued for it by a loop over the tenants.</summary>
public sealed record TenantRound(string Tag) : IJob;

/// <summary>Records the tenant the round runs in.</summary>
public sealed class TenantRoundHandler(Recorder recorder) : IJobHandler<TenantRound>
{
    public Task Handle(TenantRound job)
    {
        recorder.Add($"{job.Tag}:{TenantInFlight.Key}");
        return Task.CompletedTask;
    }
}

/// <summary>
///     <c>Jobs.Enqueue(job, tenant: t.Id)</c>: the job is the named tenant's, whatever tenant is in flight where it is
///     enqueued — what <c>Tenant.Where(…).ForEach(t =&gt; Jobs.Enqueue(…, tenant: t.Id))</c> writes.
/// </summary>
public sealed class JobEnqueueInTenantTests
{
    private static readonly Guid Acme = new("3d0f6a52-8f1e-4b9a-a7c3-0000000000a1");
    private static readonly Guid Globex = new("3d0f6a52-8f1e-4b9a-a7c3-0000000000b2");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_job_enqueued_for_a_tenant_runs_in_that_tenant_not_the_one_in_flight()
    {
        var recorder = new Recorder();
        await using var db = await StartAsync(recorder);
        using var jobs = Jobs.Fake();
        using var acme = TenantInFlight.Use(Acme);

        await Jobs.Enqueue(new TenantRound("round"), tenant: Globex, cancellationToken: Ct);
        await jobs.Run(Ct);

        Assert.Equal([$"round:{Globex}"], recorder.Values);
    }

    [Fact]
    public async Task A_numbered_or_text_tenant_key_names_the_tenant_it_carries()
    {
        var recorder = new Recorder();
        await using var db = await StartAsync(recorder);
        using var jobs = Jobs.Fake();

        await Jobs.Enqueue(new TenantRound("number"), tenant: 42, cancellationToken: Ct);
        await Jobs.Enqueue(new TenantRound("text"), tenant: Globex.ToString(), cancellationToken: Ct).InLane("rounds");
        await jobs.Run(Ct);

        Assert.Equal([$"number:{TenantNumber.ToGuid(42)}", $"text:{Globex}"], recorder.Values);
        jobs.Enqueued<TenantRound>().InLane("rounds").Once();
    }

    private static Task<TestDatabase> StartAsync(Recorder recorder) =>
        TestDatabase.Start(
            o => o.UseSqlite("Data Source=:memory:"),
            services: s => s.AddSingleton(recorder),
            cancellationToken: Ct);
}
