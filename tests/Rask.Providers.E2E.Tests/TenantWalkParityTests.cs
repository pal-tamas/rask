using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Providers.E2E.Tests;

/// <summary>A wharf: the app's tenant in this suite, which closes for good and is then left out of the rounds.</summary>
public sealed class Wharf : Aggregate<Guid>
{
    private Wharf() { } // EF materialization

    public string Name { get; private set; } = "";

    public bool Archived { get; private set; }

    public static Wharf Open(Guid id, string name)
    {
        var wharf = new Wharf { Name = name };
        typeof(Entity<Guid>).GetProperty(nameof(Id))!.SetValue(wharf, id); // the test's own fixed key, as a stored one is put in place
        return wharf;
    }

    public void Archive() => Archived = true;
}

/// <summary>A crate on a wharf: it belongs to the wharf in flight when it is written, and never says so itself.</summary>
public sealed class Crate : Aggregate<Guid>, IBelongsTo<Wharf>
{
    private Crate() { } // EF materialization

    public string Label { get; private set; } = "";

    public static Crate Labelled(string label) => new() { Label = label };
}

/// <summary>A wharf's beacon: only a keeper writes it.</summary>
[Authorize(Roles = "Keeper")]
public sealed class Beacon : Aggregate<Guid>, IBelongsTo<Wharf>
{
    private Beacon() { } // EF materialization

    public string Name { get; private set; } = "";

    public static Beacon Lit(string name) => new() { Name = name };
}

public sealed class WharfDbContext(DbContextOptions<WharfDbContext> options) : DbContext(options), ITenantScoped
{
    public const string Schema = "rask_tenant_walk";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<Wharf>();
        modelBuilder.Entity<Crate>();
        modelBuilder.Entity<Beacon>();
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>A stock-take one wharf gets, enqueued for it by a round over the wharves.</summary>
public sealed record StockTake(string Label) : IJob;

/// <summary>What each stock-take saw: the tenant it ran in and whether it ran as the system.</summary>
public sealed class StockTakeLog
{
    private readonly ConcurrentQueue<string> _seen = new();

    public IReadOnlyList<string> Seen => [.. _seen];

    public void Add(string seen) => _seen.Enqueue(seen);
}

/// <summary>Notes where it runs and writes a crate there.</summary>
public sealed class StockTakeHandler(StockTakeLog log) : IJobHandler<StockTake>
{
    public async Task Handle(StockTake job)
    {
        log.Add($"{TenantInFlight.Key}:{(Current.IsSystem ? "system" : "user")}");
        await Crate.Labelled(job.Label).Save(cancellationToken: Current.Cancellation);
    }
}

/// <summary>
///     <c>await Wharf.Where(w =&gt; !w.Archived).ForEach(…)</c> over the app's tenants on every provider: each step runs in
///     its tenant as the system, its writes land in that tenant and no other, an archived tenant is left out, an
///     <c>[Authorize]</c> write is the system's, a failing step stops the walk and puts the caller back, and
///     <c>Jobs.Enqueue(job, tenant:)</c> runs the job in the tenant it names — and refuses one the app has no row for.
/// </summary>
public abstract class TenantWalkParityTests(ProviderLeg leg) : ParityTests<WharfDbContext>(leg)
{
    private static readonly Guid North = new("7c2e4a10-5b3d-4e6f-8a9b-0000000000a1");
    private static readonly Guid South = new("7c2e4a10-5b3d-4e6f-8a9b-0000000000b2");
    private static readonly Guid Closed = new("7c2e4a10-5b3d-4e6f-8a9b-0000000000c3");

    [Fact]
    public async Task Each_step_runs_in_its_tenant_as_the_system_and_its_write_lands_there_alone()
    {
        RequireServer();
        await SeedAsync();
        using var bound = Bind();
        var seen = new List<(Guid Wharf, Guid? InFlight, bool System)>();

        await Wharf.Where(w => !w.Archived).ForEach(async w =>
        {
            seen.Add((w.Id, TenantInFlight.Key, Current.IsSystem));
            await Crate.Labelled($"for {w.Name}").Save(cancellationToken: Ct);
        });

        Assert.Equal([North, South], seen.Select(static s => s.Wharf).Order());
        Assert.All(seen, static s => Assert.Equal(s.Wharf, s.InFlight));
        Assert.All(seen, static s => Assert.True(s.System));
        Assert.Equal(["for North"], await LabelsAsync(North));
        Assert.Equal(["for South"], await LabelsAsync(South));
        Assert.Empty(await LabelsAsync(Closed));
        Assert.False(Current.IsSystem);
        Assert.Null(TenantInFlight.Key);
    }

    [Fact]
    public async Task A_write_the_signed_in_user_may_not_make_is_the_systems_inside_the_walk()
    {
        RequireServer();
        await SeedAsync();
        using var bound = Bind();
        using var sailor = Current.UsePrincipal(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "sailor")], "Test")));

        using (TenantInFlight.Use(North))
        {
            await Assert.ThrowsAnyAsync<Forbidden>(() => Beacon.Lit("by the sailor").Save(cancellationToken: Ct));
        }

        await Wharf.Where(w => !w.Archived).ForEach(async w => await Beacon.Lit($"for {w.Name}").Save(cancellationToken: Ct));

        Assert.Equal(["for North", "for South"], await BeaconsAsync());
        Assert.Equal("sailor", Current.Principal?.Identity?.Name);
    }

    [Fact]
    public async Task A_step_that_throws_stops_the_walk_keeps_what_was_saved_and_puts_the_caller_back()
    {
        RequireServer();
        await SeedAsync();
        using var bound = Bind();
        var caller = Guid.NewGuid();
        using var ops = Current.UsePrincipal(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "ops")], "Test")));
        using var callersTenant = TenantInFlight.Use(caller);
        var walked = new List<string>();

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => Wharf.Where(_ => true).ForEach(async w =>
        {
            walked.Add(w.Name);
            await Crate.Labelled($"for {w.Name}").Save(cancellationToken: Ct);
            if (w.Id == South)
            {
                throw new InvalidOperationException("South's manifest does not add up");
            }
        }));

        Assert.Equal("South's manifest does not add up", thrown.Message);
        Assert.Equal(["North", "South"], walked);
        Assert.Equal(["for North"], await LabelsAsync(North));
        Assert.Equal(["for South"], await LabelsAsync(South));
        Assert.Empty(await LabelsAsync(Closed));
        Assert.False(Current.IsSystem);
        Assert.Equal("ops", Current.Principal?.Identity?.Name);
        Assert.Equal(caller, TenantInFlight.Key);
    }

    [Fact]
    public async Task A_round_enqueues_one_job_per_live_tenant_and_each_runs_there_as_the_system()
    {
        RequireServer();
        await SeedAsync();
        using var bound = Bind();
        var log = new StockTakeLog();
        await using var app = App(log);
        using var work = Ambient.Enter(app);
        using var jobs = Jobs.Fake();

        await Wharf.Where(w => !w.Archived).ForEach(w => Jobs.Enqueue(new StockTake($"counted {w.Name}"), tenant: w.Id));
        await jobs.Run(Ct);

        Assert.Equal([$"{North}:system", $"{South}:system"], log.Seen.Order(StringComparer.Ordinal));
        Assert.Equal(["counted North"], await LabelsAsync(North));
        Assert.Equal(["counted South"], await LabelsAsync(South));
        Assert.Empty(await LabelsAsync(Closed));
    }

    [Fact]
    public async Task A_job_for_a_tenant_with_no_row_is_refused_and_one_for_an_archived_tenant_runs_there()
    {
        RequireServer();
        await SeedAsync();
        using var bound = Bind();
        var log = new StockTakeLog();
        await using var app = App(log);
        using var work = Ambient.Enter(app);
        using var jobs = Jobs.Fake();
        var nowhere = Guid.NewGuid();

        var refused = await Assert.ThrowsAsync<ArgumentException>(() =>
            Jobs.Enqueue(new StockTake("lost"), tenant: nowhere, cancellationToken: Ct).AsTask());
        await Jobs.Enqueue(new StockTake("archived"), tenant: Closed, cancellationToken: Ct);
        await jobs.Run(Ct);

        Assert.Contains(nowhere.ToString(), refused.Message, StringComparison.Ordinal);
        Assert.Equal([$"{Closed}:system"], log.Seen);
        Assert.Equal(["archived"], await LabelsAsync(Closed));
        jobs.Enqueued<StockTake>().Once();
    }

    private protected override WharfDbContext Open() => Leg.Open<WharfDbContext>(o => new WharfDbContext(o));

    // The app's services a job's handler is dispatched through.
    private static ServiceProvider App(StockTakeLog log)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(log);
        services.AddRaskCqrs();
        return services.BuildServiceProvider();
    }

    // Both halves of the model surface on this leg, and Wharf named as the app's tenant, for this flow alone — as the
    // generated registration of the aggregate that says ITenant names it. Not async, so the binding stays with the test.
    private Binding Bind()
    {
        CurrentRows.Use(new CurrentRow<WharfRead, Guid>(
            CurrentRowKind.Tenant, typeof(Wharf), static key => row => row.Id == key, static row => row.Id));
        return new(Db.Use(Open), ReadDb.Use(() => Leg.Open<RaskReadDbContext>(o => new RaskReadDbContext(o))));
    }

    private async Task SeedAsync()
    {
        await using var db = Open();
        var closed = Wharf.Open(Closed, "Closed");
        closed.Archive();
        db.AddRange(Wharf.Open(North, "North"), Wharf.Open(South, "South"), closed);
        await db.SaveChangesAsync(Ct);
    }

    private async Task<List<string>> LabelsAsync(Guid wharf)
    {
        using (TenantInFlight.Use(wharf))
        {
            await using var db = Open();
            return await db.Set<Crate>().AsNoTracking().Select(c => c.Label).OrderBy(l => l).ToListAsync(Ct);
        }
    }

    private async Task<List<string>> BeaconsAsync()
    {
        await using var db = Open();
        return await db.Set<Beacon>().IgnoreQueryFilters().AsNoTracking().Select(b => b.Name).OrderBy(n => n).ToListAsync(Ct);
    }

    private sealed class Binding(IDisposable write, IDisposable read) : IDisposable
    {
        public void Dispose()
        {
            read.Dispose();
            write.Dispose();
            CurrentRows.Reset();
        }
    }
}

// The walk binds the model surface to the test's own flow, but runs beside the suites that point it process-wide.
[Collection(SqlServerCollection.Name)]
public sealed class SqliteTenantWalkParityTests() : TenantWalkParityTests(ProviderLeg.Sqlite("tenantwalk"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerTenantWalkParityTests() : TenantWalkParityTests(ProviderLeg.SqlServer("rask_e2e_tenant_walk"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresTenantWalkParityTests() : TenantWalkParityTests(ProviderLeg.Postgres(WharfDbContext.Schema));
