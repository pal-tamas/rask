using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data;

namespace Rask.Jobs.Tests;

/// <summary>A nightly round every tenant gets: its handler says <c>[EachTenant]</c>.</summary>
public sealed record NightlyRound(string Tag) : IJob;

/// <summary>Records the tenant each run is in; the tenant <see cref="JobEachTenantTests.Broken" /> fails.</summary>
[EachTenant]
public sealed class NightlyRoundHandler(Recorder recorder) : IJobHandler<NightlyRound>
{
    public Task Handle(NightlyRound job)
    {
        var tenant = TenantInFlight.Key;
        if (tenant == JobEachTenantTests.Broken)
        {
            throw new InvalidOperationException("this tenant's round fails");
        }

        recorder.Add($"{job.Tag}:{tenant}");
        return Task.CompletedTask;
    }
}

/// <summary>
///     A depot: the tenant <see cref="JobEachTenantTests.An_archived_tenant_gets_no_run_of_a_round_and_restored_gets_the_next" />
///     archives. This assembly derives no TenantAggregate, so the test names it to CurrentRows as the generated registration would.
/// </summary>
public sealed class Depot : Aggregate<Guid>
{
    private Depot() { }

    public Rask.Values.Moment? ArchivedAt { get; }

    public new void Archive() => base.Archive();

    public new void Restore() => base.Restore();

    public static Depot Opened() => new();
}

/// <summary>
///     <c>[EachTenant]</c>: a job enqueued with no tenant runs once in every tenant, each run a job of its own — one
///     tenant's failure stops no other's — and one enqueued in a tenant runs there alone.
/// </summary>
public sealed class JobEachTenantTests : IDisposable
{
    internal static readonly Guid Broken = new("0e5c6a1d-7b7e-4c11-9a51-00000000bad0");

    private static readonly Guid Acme = new("0e5c6a1d-7b7e-4c11-9a51-0000000000a1");
    private static readonly Guid Globex = new("0e5c6a1d-7b7e-4c11-9a51-0000000000b2");

    public void Dispose() => CurrentRows.Reset();

    [Fact]
    public async Task A_job_enqueued_with_no_tenant_runs_once_in_every_tenant()
    {
        CurrentRows.Use(new Tenants(Acme, Globex));
        await using var h = new JobsHarness();

        await h.Queue.Enqueue(new NightlyRound("night"), TestContext.Current.CancellationToken);
        await h.RunUntilAsync(() => h.Recorder.Values.Count == 2);

        Assert.Equal([$"night:{Acme}", $"night:{Globex}"], h.Recorder.Values.Order(StringComparer.Ordinal));
        Assert.Equal(3, await h.CountJobsAsync());
    }

    [Fact]
    public async Task One_tenants_failure_is_its_own_and_stops_no_other_tenants_run()
    {
        CurrentRows.Use(new Tenants(Acme, Broken, Globex));
        await using var h = new JobsHarness();

        await h.Queue.Enqueue(new NightlyRound("night"), TestContext.Current.CancellationToken);
        await h.RunUntilAsync(() => h.Recorder.Values.Count == 2 && h.Logs.Any(l => l.Contains($"of tenant {Broken} failed", StringComparison.Ordinal)));

        Assert.Equal([$"night:{Acme}", $"night:{Globex}"], h.Recorder.Values.Order(StringComparer.Ordinal));
        await using var db = h.NewContext();
        var failed = await db.Set<Job>().Where(j => j.Error != null).Select(j => j.TenantId).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal<Guid?>([Broken], failed);
    }

    [Fact]
    public async Task A_job_enqueued_in_a_tenant_runs_for_that_tenant_alone()
    {
        CurrentRows.Use(new Tenants(Acme, Globex));
        await using var h = new JobsHarness();

        using (TenantInFlight.Use(Globex))
        {
            await h.Queue.Enqueue(new NightlyRound("asked"), TestContext.Current.CancellationToken);
        }
        await h.RunUntilAsync(() => h.Recorder.Values.Count == 1);

        Assert.Equal([$"asked:{Globex}"], h.Recorder.Values);
        Assert.Equal(1, await h.CountJobsAsync());
    }

    [Fact]
    public async Task The_fake_hands_a_job_with_no_tenant_to_every_tenant_and_runs_each_there()
    {
        CurrentRows.Use(new Tenants(Acme, Globex));
        var recorder = new Recorder();
        await using var db = await TestDatabase.Start(
            o => o.UseSqlite("Data Source=:memory:"),
            services: s => s.AddSingleton(recorder),
            cancellationToken: TestContext.Current.CancellationToken);
        using var jobs = Jobs.Fake();
        await Jobs.Enqueue(new NightlyRound("night"), TestContext.Current.CancellationToken);

        await jobs.Run(TestContext.Current.CancellationToken);

        Assert.Equal([$"night:{Acme}", $"night:{Globex}"], recorder.Values.Order(StringComparer.Ordinal));
        jobs.Enqueued<NightlyRound>().Exactly(3);
    }

    [Fact]
    public async Task An_archived_tenant_gets_no_run_of_a_round_and_restored_gets_the_next()
    {
        var ct = TestContext.Current.CancellationToken;
        var recorder = new Recorder();
        using var sqlite = new InMemorySqlite();
        await using var db = await TestDatabase.Start(
            o => o.UseSqlite(sqlite.ConnectionString),
            services: s => s.AddSingleton(recorder),
            cancellationToken: ct);
        CurrentRows.Use(new CurrentRow<DepotRead, Guid>(
            CurrentRowKind.Tenant, typeof(Depot), static key => row => row.Id == key, static row => row.Id));
        var north = Depot.Opened();
        var south = Depot.Opened();
        await north.Save(cancellationToken: ct);
        await south.Save(cancellationToken: ct);
        using (Current.UsePrincipal(Administrator()))
        {
            await Depot.Archive(south.Id, ct);
        }

        using (var jobs = Jobs.Fake())
        {
            await Jobs.Enqueue(new NightlyRound("archived"), ct);
            await jobs.Run(ct);
            jobs.Enqueued<NightlyRound>().Exactly(2);
        }

        using (Current.UsePrincipal(Administrator()))
        {
            await Depot.Restore(south.Id, ct);
        }

        using (var jobs = Jobs.Fake())
        {
            await Jobs.Enqueue(new NightlyRound("restored"), ct);
            await jobs.Run(ct);
        }

        Assert.Equal(
            [$"archived:{north.Id}", .. new[] { $"restored:{north.Id}", $"restored:{south.Id}" }.Order(StringComparer.Ordinal)],
            recorder.Values.Order(StringComparer.Ordinal));
    }

    private static ClaimsPrincipal Administrator() =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, Role.Admin.Name)], "Test"));

    // The tenants as CurrentRows lists them: no database behind them.
    private sealed class Tenants(params Guid[] keys) : CurrentRow(CurrentRowKind.Tenant, typeof(object))
    {
        internal override Task<IReadOnlyList<Guid>> Keys(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Guid>>(keys);

        protected override object? Load(Guid key) => null;

        protected override Task<object?> LoadAsync(Guid key, CancellationToken cancellationToken) => Task.FromResult<object?>(null);

        protected override bool Owns(object row, Guid key) => false;
    }
}
