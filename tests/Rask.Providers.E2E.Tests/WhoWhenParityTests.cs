using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Tests.Shared;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     A stamp: its factory writes who and when it was made from the user in flight and <c>Clock.Now</c>, and its
///     <c>Creating()</c> notes what it saw of them — so a test reads both back. Only an Admin may <c>Issue</c> one.
/// </summary>
public sealed class WhoStamp : Aggregate<int>
{
    private WhoStamp() { } // EF materialization

    public string Tag { get; private set; } = "";

    public Guid? MadeFor { get; private set; }

    public DateTimeOffset MadeAt { get; private set; }

    // What each stamp's Creating() saw, by its tag: tests on every provider run at once, so each names its own tags.
    internal static ConcurrentDictionary<string, WhoSaw> Seen { get; } = new(StringComparer.Ordinal);

    // Where a test makes two flows meet before they save, so their saves overlap; per flow, so the suites never share one.
    internal static AsyncLocal<Func<Task>?> Meet { get; } = new();

    // The user in flight is what User.Current is read by; Clock.Now is the test's clock when one is in scope.
    public static WhoStamp Made(string tag) => new() { Tag = tag, MadeFor = CurrentUser.Id, MadeAt = Clock.Now };

    public static async Task<WhoStamp> MadeTogether(string tag)
    {
        await (Meet.Value?.Invoke() ?? Task.CompletedTask);
        return Made(tag);
    }

    [Authorize(Roles = "Admin")]
    private static WhoStamp Issue(string tag) => Made(tag);

    protected override async IAsyncEnumerable<Problem> Creating()
    {
        Seen[Tag] = new WhoSaw(CurrentUser.Id, Clock.Now, Current.Principal?.IsInRole("Admin") == true);
        yield break;
    }
}

/// <summary>Who and when a hook saw: the user in flight, <c>Clock.Now</c>, and whether the principal is an Admin.</summary>
public sealed record WhoSaw(Guid? User, DateTimeOffset Now, bool Admin);

public sealed class WhoWhenDbContext(DbContextOptions<WhoWhenDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_whowhen";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<WhoStamp>();
        modelBuilder.AddRaskJobs();
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>Makes a stamp in a job; then, when it names one, issues a second, which only an Admin may.</summary>
public sealed record StampJob(string Tag, string? Issued = null) : IJob;

public sealed class StampJobHandler : IJobHandler<StampJob>
{
    public async Task Handle(StampJob command)
    {
        await WhoStamp.Made(command.Tag).Save(cancellationToken: Current.Cancellation);
        if (command.Issued is { } issued)
        {
            try
            {
                await WhoStamp.Issue(issued, Current.Cancellation);
            }
            catch (Forbidden)
            {
                // Refused: no stamp of that tag, which the test reads.
            }
        }
    }
}

/// <summary>
///     <c>User.Current</c> and <c>Clock.Now</c> inside an aggregate's factory and its hooks on every provider: the signed-in
///     user and the test's clock in a save, the enqueuer in a job and nobody in a scheduled one, never another flow's user,
///     and an <c>[Authorize]</c> on a factory asked of whoever the work is for.
/// </summary>
public abstract class WhoWhenParityTests(ProviderLeg leg) : ParityTests<WhoWhenDbContext>(leg)
{
    private static readonly DateTimeOffset Monday = new(2026, 3, 2, 9, 30, 0, TimeSpan.Zero);

    private protected override WhoWhenDbContext Open() => Leg.Open<WhoWhenDbContext>(o => new WhoWhenDbContext(o));

    [Fact]
    public async Task A_factory_and_its_hook_read_the_signed_in_user_and_the_test_clock()
    {
        RequireServer();
        var (ann, tag) = (Guid.NewGuid(), Tag());

        await OnTheSurface(async () =>
        {
            using var clock = AmbientClock.Use(new ManualClock(Monday));
            using var signedIn = Current.UsePrincipal(Signed(ann));
            return await WhoStamp.Made(tag).Save(cancellationToken: Ct);
        });

        var stored = await Stored(tag);
        Assert.Equal((ann, Monday), (stored.MadeFor, stored.MadeAt.ToUniversalTime()));
        Assert.Equal(new WhoSaw(ann, Monday, Admin: false), WhoStamp.Seen[tag]);
    }

    [Fact]
    public async Task Two_users_saving_at_once_each_see_only_themselves()
    {
        RequireServer();
        var (ann, bob) = (Guid.NewGuid(), Guid.NewGuid());
        var rounds = new Rounds(5);

        var saved = await OnTheSurface(() => Task.WhenAll(SaveAs(ann, 0, rounds), SaveAs(bob, 1, rounds)));

        Assert.All(saved[0], tag => Assert.Equal(ann, WhoStamp.Seen[tag].User));
        Assert.All(saved[1], tag => Assert.Equal(bob, WhoStamp.Seen[tag].User));
        await using var db = Open();
        var madeFor = await db.Set<WhoStamp>().GroupBy(s => s.MadeFor).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(Ct);
        Assert.Equal([(ann, 5), (bob, 5)], madeFor.Select(g => (g.Key!.Value, g.Count)).Order().ToList());
        Assert.All(await db.Set<WhoStamp>().ToListAsync(Ct), s => Assert.StartsWith(s.MadeFor!.Value.ToString("N"), s.Tag, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_factory_under_Authorize_refuses_a_signed_in_user_without_its_role()
    {
        RequireServer();
        var (refusedTag, issuedTag) = (Tag(), Tag());

        var refused = await OnTheSurface(async () =>
        {
            Forbidden refusal;
            using (Current.UsePrincipal(Signed(Guid.NewGuid(), "Deckhand")))
            {
                refusal = await Assert.ThrowsAnyAsync<Forbidden>(() => WhoStamp.Issue(refusedTag, Ct));
            }

            using (Current.UsePrincipal(Signed(Guid.NewGuid(), "Admin")))
            {
                await WhoStamp.Issue(issuedTag, Ct);
            }

            return refusal;
        });

        await using var db = Open();
        Assert.Contains("Admin", refused.Message, StringComparison.Ordinal);
        Assert.Equal([issuedTag], await db.Set<WhoStamp>().Select(s => s.Tag).ToListAsync(Ct));
    }

    [Fact]
    public async Task A_job_runs_its_hooks_as_the_user_who_enqueued_it_with_their_roles_never_the_processors()
    {
        RequireServer();
        var (ann, dan) = (Guid.NewGuid(), Guid.NewGuid());
        var (annTag, annIssued, danTag, danIssued) = (Tag(), Tag(), Tag(), Tag());
        await using var host = Host();
        var jobs = host.GetRequiredService<IJobs>();
        using (Current.UsePrincipal(Signed(ann, "Admin")))
        {
            await jobs.Enqueue(new StampJob(annTag, annIssued), Ct);
        }

        using (Current.UsePrincipal(Signed(dan, "Deckhand")))
        {
            await jobs.Enqueue(new StampJob(danTag, danIssued), Ct);
        }

        // The host runs where somebody else — an Admin — is signed in: neither job may run as them.
        await RunJobs(host, expected: 2, Signed(Guid.NewGuid(), "Admin"));

        Assert.Equal(new WhoSaw(ann, WhoStamp.Seen[annTag].Now, Admin: true), WhoStamp.Seen[annTag]);
        Assert.Equal(new WhoSaw(dan, WhoStamp.Seen[danTag].Now, Admin: false), WhoStamp.Seen[danTag]);
        Assert.Equal(ann, WhoStamp.Seen[annIssued].User);
        Assert.False(WhoStamp.Seen.ContainsKey(danIssued));
        Assert.Equal(ann, (await Stored(annTag)).MadeFor);
    }

    [Fact]
    public async Task A_scheduled_job_runs_its_hooks_for_nobody()
    {
        RequireServer();
        var (tag, issued) = (Tag(), Tag());
        await using var host = Host(o => o.Run(() => new StampJob(tag, issued)).Every(TimeSpan.FromHours(1)).RunOnFirstStart());

        await RunJobs(host, expected: 1, Signed(Guid.NewGuid(), "Admin"));

        Assert.Equal((null, false), (WhoStamp.Seen[tag].User, WhoStamp.Seen[tag].Admin));
        Assert.False(WhoStamp.Seen.ContainsKey(issued));
        Assert.Null((await Stored(tag)).MadeFor);
    }

    // Each user saves one stamp a round, both flows meeting before every round so their saves overlap.
    private static async Task<string[]> SaveAs(Guid user, int side, Rounds rounds)
    {
        using var signedIn = Current.UsePrincipal(Signed(user));
        var tags = new List<string>();
        for (var round = 0; round < rounds.Count; round++)
        {
            var meeting = round;
            WhoStamp.Meet.Value = () => rounds.Both(meeting, side);
            var tag = $"{user:N}-{round}";
            await (await WhoStamp.MadeTogether(tag)).Save(cancellationToken: Ct);
            tags.Add(tag);
        }

        return [.. tags];
    }

    // The processor started where `elsewhere` is signed in, until `expected` jobs ended.
    private async Task RunJobs(ServiceProvider host, int expected, ClaimsPrincipal elsewhere)
    {
        var processor = host.GetServices<IHostedService>().OfType<JobProcessor<WhoWhenDbContext>>().Single();
        await OnTheSurface(async () =>
        {
            using (Current.UsePrincipal(elsewhere))
            {
                await processor.StartAsync(CancellationToken.None);
            }

            try
            {
                var deadline = DateTime.UtcNow.AddSeconds(60);
                while (await Ended() < expected)
                {
                    Assert.True(DateTime.UtcNow < deadline, $"{expected} jobs never ended");
                    await Task.Delay(50, Ct);
                }
            }
            finally
            {
                await processor.StopAsync(CancellationToken.None);
            }

            return true;
        });
    }

    private async Task<int> Ended()
    {
        await using var db = Open();
        return await db.Set<Job>().CountAsync(j => j.ProcessedAt != null, Ct);
    }

    private ServiceProvider Host(Action<JobsOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRaskCqrs();
        services.AddRaskJobs<WhoWhenDbContext>(o =>
        {
            o.PollInterval = TimeSpan.FromMilliseconds(20);
            configure?.Invoke(o);
        });
        services.AddSingleton<IDbContextFactory<WhoWhenDbContext>>(new OnTheLeg(Open));
        return services.BuildServiceProvider();
    }

    private async Task<WhoStamp> Stored(string tag)
    {
        await using var db = Open();
        return await db.Set<WhoStamp>().SingleAsync(s => s.Tag == tag, Ct);
    }

    private static string Tag() => Guid.NewGuid().ToString("N");

    private static ClaimsPrincipal Signed(Guid user, params string[] roles) => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, user.ToString()), .. roles.Select(role => new Claim(ClaimTypes.Role, role))],
        "Test",
        ClaimTypes.Name,
        ClaimTypes.Role));

    // The processor's contexts, opened on the leg as the suite's own are.
    private sealed class OnTheLeg(Func<WhoWhenDbContext> open) : IDbContextFactory<WhoWhenDbContext>
    {
        public WhoWhenDbContext CreateDbContext() => open();
    }

    // Two flows, side 0 and side 1, each arriving at a round and going on only once the other has arrived too.
    private sealed class Rounds(int count)
    {
        private readonly TaskCompletionSource[][] _arrived =
            [.. Enumerable.Range(0, count).Select(_ => new[] { Arrival(), Arrival() })];

        public int Count => count;

        public Task Both(int round, int side)
        {
            _arrived[round][side].TrySetResult();
            return Task.WhenAll(_arrived[round].Select(arrival => arrival.Task)).WaitAsync(TimeSpan.FromSeconds(30), Ct);
        }

        private static TaskCompletionSource Arrival() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}

// Db.Configure is process-wide, so the SQLite leg runs in a collection that runs alone, as the servers' do.
[Collection(SqlServerCollection.Name)]
public sealed class SqliteWhoWhenParityTests() : WhoWhenParityTests(ProviderLeg.Sqlite("whowhen"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerWhoWhenParityTests() : WhoWhenParityTests(ProviderLeg.SqlServer("rask_e2e_whowhen"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresWhoWhenParityTests() : WhoWhenParityTests(ProviderLeg.Postgres(WhoWhenDbContext.Schema));
