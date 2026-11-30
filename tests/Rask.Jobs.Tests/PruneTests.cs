using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Data;
using Rask.TestSupport;
using Rask.Values;

namespace Rask.Background.Tests;

/// <summary>
///     <c>b.Prune(x =&gt; …)</c> in an aggregate's <c>Configure</c>: a recurring job that deletes the rows its predicate matches,
///     in batches, across tenants, reading the clock at each run — and a boot that refuses a prune it cannot run.
/// </summary>
public sealed class PruneTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly InMemorySqlite _db = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_prune_deletes_the_rows_it_matches_and_keeps_the_others()
    {
        using var clock = AmbientClock.Use(new ManualClock(Noon));
        await using var database = await Start();
        await Add(database, Login.Until(Noon.UtcDateTime.AddHours(-2)), Login.Until(Noon.UtcDateTime.AddHours(-1)), Login.Until(Noon.UtcDateTime.AddHours(1)));

        var deleted = await Declared<Login>().Run(Ct);

        Assert.Equal(2, deleted);
        Assert.Equal([Noon.UtcDateTime.AddHours(1)], await database.Context.Set<Login>().Select(l => l.ExpiresAt).ToListAsync(Ct));
    }

    [Fact]
    public async Task The_clock_in_the_predicate_is_read_at_each_run_not_when_the_model_was_built()
    {
        var manual = new ManualClock(Noon);
        using var clock = AmbientClock.Use(manual);
        await using var database = await Start();
        await Add(database, Login.Until(Noon.UtcDateTime.AddHours(1)), Login.Until(Noon.UtcDateTime.AddDays(1)));
        var prune = Declared<Login>();

        var before = await prune.Run(Ct);
        manual.Advance(TimeSpan.FromHours(2));
        var after = await prune.Run(Ct);

        Assert.Equal((0, 1), (before, after));
        Assert.Equal(1, await database.Context.Set<Login>().CountAsync(Ct));
    }

    [Fact]
    public async Task One_batch_deletes_at_most_its_size_and_a_run_goes_on_until_none_is_left()
    {
        using var clock = AmbientClock.Use(new ManualClock(Noon));
        await using var database = await Start();
        await Add(database, [.. Enumerable.Range(1, 5).Select(i => Login.Until(Noon.UtcDateTime.AddMinutes(-i)))]);

        var batch = await BulkPrune.Batch<Login>(l => l.ExpiresAt < Clock.Now.UtcDateTime, 2, Ct);
        var rest = await Declared<Login>().Run(Ct);

        Assert.Equal((2, 3), (batch, rest));
        Assert.Equal(0, await database.Context.Set<Login>().CountAsync(Ct));
    }

    [Fact]
    public async Task A_prune_runs_across_every_tenant()
    {
        await using var database = await Start();
        var acme = PruneShop.Open();
        var globex = PruneShop.Open();
        await Add(database, acme, globex);
        foreach (var shop in new[] { acme, globex })
        {
            using (Tenant.Use(shop.Id))
            {
                await Add(database, Visit.Of(old: true), Visit.Of(old: false));
            }
        }

        var deleted = await Declared<Visit>().Run(Ct);

        Assert.Equal(2, deleted);
        using (Tenant.Across())
        {
            Assert.False(await database.Context.Set<Visit>().AnyAsync(v => v.Old, Ct));
            Assert.Equal(2, await database.Context.Set<Visit>().CountAsync(Ct));
        }
    }

    [Fact]
    public async Task A_prune_of_a_soft_deleted_aggregate_removes_the_stamped_rows_for_good_and_keeps_the_live_ones()
    {
        await using var database = await Start();
        await Add(database, Draft.Named("kept"), Draft.Named("retired"));
        await Draft.DeleteWhere(d => d.Name == "retired", Ct);

        var deleted = await Declared<Draft>().Run(Ct);

        Assert.Equal(1, deleted);
        Assert.Equal(["kept"], await database.Context.Set<Draft>().IgnoreQueryFilters().Select(d => d.Name).ToListAsync(Ct));
    }

    [Fact]
    public async Task A_run_of_a_prune_the_model_no_longer_declares_deletes_nothing()
    {
        await using var database = await Start();

        var declared = new PruneJob("Nowhere.Gone").Declared();

        Assert.Null(declared);
    }

    [Fact]
    public void A_prune_reaches_the_built_model_and_not_the_one_a_migration_snapshot_is_written_from()
    {
        using var db = new PruneContext(new DbContextOptionsBuilder<PruneContext>().UseSqlite(_db.ConnectionString).Options);

        var designed = db.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(Login))!;
        var built = db.Model.FindEntityType(typeof(Login))!;

        Assert.DoesNotContain(designed.GetAnnotations(), a => a.Name.StartsWith("Rask:Prune", StringComparison.Ordinal));
        Assert.IsType<PruneDeclaration>(BulkPrune.Of(built), exactMatch: false);
    }

    [Fact]
    public async Task The_boot_puts_each_prune_on_the_recurring_schedule_by_its_name()
    {
        await using var app = App<PruneContext>();

        await Start(app);

        var options = app.GetRequiredService<JobsOptions>();
        var schedules = options.RecurringJobs.ToDictionary(r => r.Name, r => r.Schedule!.ToString());
        Assert.Equal("every 1h", schedules["Prune:Login"]);
        Assert.Equal("daily at 03:00", schedules["Prune:Visit"]);
        Assert.Equal("every Sunday at 04:00", schedules["Prune:Draft"]);
        Assert.True(options.RecurringJobs.Single(r => r.Name == "Prune:Login").RunsOnFirstStart);
    }

    [Fact]
    public async Task A_booted_processor_runs_a_prune_on_its_first_start_and_the_rows_are_gone()
    {
        using var clock = AmbientClock.Use(new ManualClock(Noon));
        await using var app = App<PruneContext>(o => o.PollInterval = TimeSpan.FromMilliseconds(20));
        await using (var db = await app.GetRequiredService<IDbContextFactory<PruneContext>>().CreateDbContextAsync(Ct))
        {
            await db.Database.EnsureCreatedAsync(Ct);
            db.Add(Login.Until(Noon.UtcDateTime.AddDays(-1)));
            await db.SaveChangesAsync(Ct);
        }

        await Start(app);
        try
        {
            await WaitFor.True(async () =>
            {
                await using var db = await app.GetRequiredService<IDbContextFactory<PruneContext>>().CreateDbContextAsync(Ct);
                return !await db.Set<Login>().AnyAsync(Ct);
            });
        }
        finally
        {
            await Stop(app);
        }
    }

    [Fact]
    public async Task A_prune_with_no_schedule_fails_the_boot()
    {
        await using var app = App<UnscheduledPruneContext>();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Start(app));

        Assert.Contains("Login's b.Prune(…) has no schedule", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_prune_of_an_aggregate_with_an_OnDelete_hook_fails_the_boot()
    {
        DeleteHooks.Register(typeof(HookedRow), static _ => { });
        await using var app = App<HookedPruneContext>();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Start(app));

        Assert.Contains("HookedRow declares OnDelete()", refused.Message, StringComparison.Ordinal);
        Assert.Contains("HookedRow.Delete(id)", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_prune_of_an_aggregate_with_a_ValidateDelete_fails_the_boot()
    {
        GeneratedDomainRules.Add<CheckedRow>([], Array.Empty<ValidationAttribute>(), validate: null, validateDelete: static _ => AsyncEnumerable.Empty<Problem>(), words: null);
        await using var app = App<CheckedPruneContext>();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Start(app));

        Assert.Contains("CheckedRow declares ValidateDelete()", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_prune_in_an_app_without_the_job_queue_fails_the_boot_naming_AddRaskJobs()
    {
        var services = new ServiceCollection();
        services.AddRaskData<PruneContext>();
        services.AddDbContextFactory<PruneContext>(o => o.UseSqlite(_db.ConnectionString));
        await using var app = services.BuildServiceProvider();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Start(app));

        Assert.Contains("AddRaskJobs<PruneContext>()", refused.Message, StringComparison.Ordinal);
        Assert.Contains("Draft, Login, Visit declare b.Prune(…)", refused.Message, StringComparison.Ordinal);
    }

    private static PruneDeclaration Declared<T>() =>
        new PruneJob(typeof(T).FullName!).Declared() ?? throw new InvalidOperationException($"{typeof(T).Name} declares no prune.");

    private static async Task Add(TestDatabase database, params object[] rows)
    {
        database.Context.AddRange(rows);
        await database.Context.SaveChangesAsync(Ct);
    }

    private Task<TestDatabase<PruneContext>> Start() =>
        TestDatabase.Start<PruneContext>(o => o.UseSqlite(_db.ConnectionString), cancellationToken: Ct);

    private ServiceProvider App<TContext>(Action<JobsOptions>? configure = null)
        where TContext : DbContext
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRaskCqrs();
        services.AddRaskData<TContext>();
        services.AddDbContextFactory<TContext>(o => o.UseSqlite(_db.ConnectionString));
        services.AddRaskJobs<TContext>(configure);
        return services.BuildServiceProvider();
    }

    // The hosted services in the order the host starts them: the boot checks and the schedule, then the processor.
    private static async Task Start(IServiceProvider app)
    {
        foreach (var service in app.GetServices<IHostedService>())
        {
            await service.StartAsync(Ct);
        }
    }

    private static async Task Stop(IServiceProvider app)
    {
        foreach (var service in app.GetServices<IHostedService>().Reverse())
        {
            await service.StopAsync(CancellationToken.None);
        }
    }
}
