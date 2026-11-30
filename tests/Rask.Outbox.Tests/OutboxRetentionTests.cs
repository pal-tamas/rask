using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Rask.Background;

namespace Rask.Outbox.Tests;

/// <summary>
/// Retention: a published message is history, kept a week and then pruned by <c>OutboxMessage</c>'s own
/// <c>b.Prune(…)</c> — the rows the processor's hourly purge deleted before, now on the schedule every prune has by
/// default, and a dead letter never.
/// </summary>
public sealed class OutboxRetentionTests : IDisposable
{
    private readonly InMemorySqlite _db = new();
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly IDisposable _ambient;
    private ServiceProvider? _provider;

    public OutboxRetentionTests() => _ambient = AmbientClock.Use(_clock);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Published_messages_older_than_a_week_are_pruned()
    {
        Build();
        var now = _clock.GetUtcNow().UtcDateTime;

        await SeedAsync(
            Message(processedAt: now.AddDays(-8)),    // published, stale  -> goes
            Message(processedAt: now.AddDays(-6)));   // published, recent -> stays

        await BatteryPrune.Run(_provider!, "OutboxMessage", Ct);

        var survivor = Assert.Single(await AllAsync());
        Assert.Equal(Timestamp.Create(now.AddDays(-6)), survivor.ProcessedAt);
    }

    [Fact]
    public async Task A_dead_letter_is_never_pruned_however_old_it_is()
    {
        // The row an operator still needs. It has no ProcessedAt, so the predicate can't see it — and that has to hold
        // for a message far older than any cutoff.
        Build();
        var now = _clock.GetUtcNow().UtcDateTime;

        await SeedAsync(
            Message(occurredAt: now.AddYears(-1), attempts: 10, error: "gave up"),   // dead letter
            Message(occurredAt: now.AddYears(-1)),                                   // still pending
            Message(processedAt: now.AddDays(-30)));                                 // published -> goes

        await BatteryPrune.Run(_provider!, "OutboxMessage", Ct);

        var rows = await AllAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, m => Assert.Null(m.ProcessedAt));
    }

    [Fact]
    public async Task A_configured_keep_replaces_the_week()
    {
        Build(o => o.Prune["OutboxMessage"].Keep = TimeSpan.FromDays(1));
        var now = _clock.GetUtcNow().UtcDateTime;

        await SeedAsync(Message(processedAt: now.AddDays(-2)), Message(processedAt: now.AddHours(-12)));

        await BatteryPrune.Run(_provider!, "OutboxMessage", Ct);

        var survivor = Assert.Single(await AllAsync());
        Assert.Equal(Timestamp.Create(now.AddHours(-12)), survivor.ProcessedAt);
    }

    [Fact]
    public async Task Turning_the_prune_off_keeps_every_message_and_takes_it_off_the_schedule()
    {
        Build(o => o.Prune["OutboxMessage"].Off = true);

        await BatteryPrune.Schedule(_provider!, Ct);

        Assert.DoesNotContain(_provider!.GetRequiredService<JobsOptions>().RecurringJobs, r => r.Name == "Prune:OutboxMessage");
    }

    [Fact]
    public async Task The_prune_runs_daily_at_three_and_keeps_a_week_by_default()
    {
        Build();

        await BatteryPrune.Schedule(_provider!, Ct);

        var prune = BatteryPrune.Of(_provider!, "OutboxMessage");
        Assert.Equal(("daily at 03:00", TimeSpan.FromDays(7)), (prune.Schedule!.ToString(), prune.Keep));
    }

    [Fact]
    public async Task Times_either_side_of_the_autumn_hour_are_stored_and_pruned_as_the_utc_instants_they_are()
    {
        // In Budapest both rows were published at 02:30 on the wall: only their instants tell them apart, and the
        // cutoff (01:00Z) falls between them.
        using var zone = AmbientClock.UseZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest"));
        _clock.Advance(new DateTimeOffset(2026, 11, 1, 1, 0, 0, TimeSpan.Zero) - _clock.GetUtcNow());
        Build();
        var first = new DateTime(2026, 10, 25, 0, 30, 0, DateTimeKind.Utc);
        var second = new DateTime(2026, 10, 25, 1, 30, 0, DateTimeKind.Utc);
        await SeedAsync(Message(occurredAt: first, processedAt: first), Message(occurredAt: second, processedAt: second));

        await BatteryPrune.Run(_provider!, "OutboxMessage", Ct);

        var survivor = Assert.Single(await AllAsync());
        Assert.Equal(new DateTimeOffset(second), survivor.OccurredAt.Utc);
        Assert.Equal(new DateTimeOffset(second), survivor.ProcessedAt!.Utc);
        Assert.Equal(new DateTime(2026, 10, 25, 2, 30, 0), survivor.ProcessedAt.WallIn(Clock.Zone));
        Assert.Equal(["2026-10-25 01:30:00"], await StoredProcessedAtAsync());
    }

    [Fact]
    public async Task A_backlog_larger_than_one_batch_is_fully_drained_in_a_single_run()
    {
        // The first run on an app that has been running without retention has to catch up rather than remove one
        // batch a day — otherwise a large table never shrinks.
        Build();
        var now = _clock.GetUtcNow().UtcDateTime;

        await SeedAsync([.. Enumerable.Range(0, 2500).Select(_ => Message(processedAt: now.AddDays(-30)))]);

        await BatteryPrune.Run(_provider!, "OutboxMessage", Ct);

        Assert.Empty(await AllAsync());
    }

    public void Dispose()
    {
        _provider?.Dispose();
        _ambient.Dispose();
        _db.Dispose();
    }

    private void Build(Action<JobsOptions>? jobs = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(_clock);
        services.AddRaskCqrs();
        services.AddRaskData<OutboxDbContext>();
        services.AddRaskOutbox<OutboxDbContext>();
        services.AddRaskJobs<OutboxDbContext>(jobs);
        services.AddDbContextFactory<OutboxDbContext>((sp, o) => o
            .UseSqlite(_db.ConnectionString)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));

        _provider = services.BuildServiceProvider();
        using var db = NewContext();
        db.Database.EnsureCreated();
    }

    private OutboxDbContext NewContext() =>
        _provider!.GetRequiredService<IDbContextFactory<OutboxDbContext>>().CreateDbContext();

    private async Task<List<OutboxMessage>> AllAsync()
    {
        await using var db = NewContext();
        return await db.Set<OutboxMessage>().OrderBy(m => m.Id).ToListAsync();
    }

    // The processed column as the database holds it, read past every converter.
    private async Task<List<string>> StoredProcessedAtAsync()
    {
        await using var db = NewContext();
        return await db.Database.SqlQueryRaw<string>("SELECT \"ProcessedAt\" AS \"Value\" FROM \"OutboxMessage\"").ToListAsync();
    }

    private async Task SeedAsync(params OutboxMessage[] messages)
    {
        await using var db = NewContext();
        db.Set<OutboxMessage>().AddRange(messages);
        await db.SaveChangesAsync();
    }

    // A row in a state the production API cannot reach on its own: retention is about rows that have
    // already been published, or already failed their way to a dead letter. Written through the entity's own
    // private setters with [UnsafeAccessor] — the same mechanism Rask's generated writes use — rather than
    // widening OutboxMessage so a test can reach them.
    private OutboxMessage Message(
        DateTime? occurredAt = null, DateTime? processedAt = null, int attempts = 0, string? error = null)
    {
        var message = OutboxMessage.For("Some.Event", "{}", "Some.Handler:Some.Event", Timestamp.Create(occurredAt ?? _clock.GetUtcNow().UtcDateTime));

        if (processedAt is { } published)
        {
            message.Published(Timestamp.Create(published));
        }

        if (error is not null)
        {
            message.Failed(error);
        }

        SetAttempts(message) = attempts;
        return message;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "<Attempts>k__BackingField")]
    private static extern ref int SetAttempts(OutboxMessage message);
}
