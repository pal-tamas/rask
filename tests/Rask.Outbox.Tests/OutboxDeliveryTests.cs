using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Tests.Shared;
using Rask.Values;

namespace Rask.Outbox.Tests;

/// <summary>One line of a delivery; the handler fails on the numbers <see cref="DeliveryLog.Failing" /> holds.</summary>
public sealed record Lined(int Number) : IEvent;

/// <summary>An event stored under a name of its own, not its type's.</summary>
[Event("outbox.tests.stamped")]
public sealed record Stamped(int Number) : IEvent;

/// <summary>What the delivery handlers ran, in order, and which lines fail.</summary>
public sealed class DeliveryLog
{
    private readonly List<int> _ran = [];

    public HashSet<int> Failing { get; } = [];

    public IReadOnlyList<int> Ran
    {
        get { lock (_ran) { return [.. _ran]; } }
    }

    public void Add(int number)
    {
        lock (_ran) { _ran.Add(number); }
    }
}

public sealed class DeliverLine(DeliveryLog log) : IDurableHandler<Lined>
{
    public Task Handle(Lined e)
    {
        if (log.Failing.Contains(e.Number))
        {
            throw new InvalidOperationException($"line {e.Number} refused");
        }

        log.Add(e.Number);
        return Task.CompletedTask;
    }
}

public sealed class DeliverStamp(DeliveryLog log) : IDurableHandler<Stamped>
{
    public Task Handle(Stamped e)
    {
        log.Add(e.Number);
        return Task.CompletedTask;
    }
}

/// <summary>
///     The outbox's delivery defaults: one aggregate's events in the order raised, a failure backed off, the inbox on, and
///     an event stored under its stable name.
/// </summary>
public sealed class OutboxDeliveryTests : IDisposable
{
    private readonly DeliveryLog _log = new();
    private readonly List<InMemorySqlite> _databases = [];
    private readonly List<ServiceProvider> _providers = [];

    public void Dispose()
    {
        foreach (var provider in _providers)
        {
            provider.Dispose();
        }

        foreach (var database in _databases)
        {
            database.Dispose();
        }
    }

    [Fact]
    public async Task One_aggregates_events_wait_behind_a_failure_while_another_aggregates_run()
    {
        var provider = Build(static o => o.RetryDelay = TimeSpan.Zero);
        _log.Failing.Add(1);
        await Save(provider, Order.PlaceRaisingAll(new Lined(1), new Lined(2), new Lined(3)));
        await Save(provider, Order.PlaceRaisingAll(new Lined(10)));

        await Processor(provider).RunCycleAsync(CancellationToken.None);
        var first = _log.Ran;
        _log.Failing.Clear();
        await Processor(provider).RunCycleAsync(CancellationToken.None);

        Assert.Equal([10], first);
        Assert.Equal([10, 1, 2, 3], _log.Ran);
        Assert.All(await Rows(provider), m => Assert.NotNull(m.ProcessedAt));
    }

    [Fact]
    public async Task A_row_held_back_behind_its_streams_failure_keeps_its_attempts()
    {
        var provider = Build(static o => o.RetryDelay = TimeSpan.Zero);
        _log.Failing.Add(1);
        await Save(provider, Order.PlaceRaisingAll(new Lined(1), new Lined(2)));

        await Processor(provider).RunCycleAsync(CancellationToken.None);

        var rows = (await Rows(provider)).ToDictionary(static m => m.Payload.Contains("1", StringComparison.Ordinal) ? 1 : 2);
        Assert.Equal(1, rows[1].Attempts);
        Assert.Equal(0, rows[2].Attempts);
        Assert.Null(rows[2].ClaimToken);
    }

    [Fact]
    public async Task A_row_waits_while_an_older_one_of_its_stream_is_claimed_elsewhere()
    {
        var provider = Build(static o => o.BatchSize = 1);
        await Save(provider, Order.PlaceRaisingAll(new Lined(1), new Lined(2)));
        await using var first = await NewContext(provider);
        await using var second = await NewContext(provider);
        var now = DateTime.UtcNow;

        var taken = await Processor(provider).ClaimAsync(first, now, CancellationToken.None);
        var behind = await Processor(provider).ClaimAsync(second, now, CancellationToken.None);

        Assert.Contains("1", Assert.Single(taken).Payload, StringComparison.Ordinal);
        Assert.Empty(behind);
    }

    [Fact]
    public async Task A_failed_row_waits_out_its_backoff_before_it_is_claimed_again()
    {
        var provider = Build(static o =>
        {
            o.RetryDelay = TimeSpan.FromMinutes(1);
            o.MaxRetryDelay = TimeSpan.FromMinutes(1);
        });
        _log.Failing.Add(1);
        await Save(provider, Order.PlaceRaisingAll(new Lined(1)));
        await Processor(provider).RunCycleAsync(CancellationToken.None);
        var failed = Assert.Single(await Rows(provider));
        await using var db = await NewContext(provider);

        var early = await Processor(provider).ClaimAsync(db, failed.NextAttemptAt!.Utc.UtcDateTime.AddSeconds(-1), CancellationToken.None);
        var due = await Processor(provider).ClaimAsync(db, failed.NextAttemptAt.Utc.UtcDateTime, CancellationToken.None);

        Assert.Empty(early);
        Assert.Single(due);
    }

    [Fact]
    public async Task A_row_remembers_the_aggregate_that_raised_it_and_a_bare_publish_none()
    {
        var provider = Build(static _ => { });
        var order = Order.PlaceRaisingAll(new Lined(1));
        await Save(provider, order);

        await provider.GetRequiredService<IEvents>().Publish(new Lined(2), TestContext.Current.CancellationToken);

        var streams = (await Rows(provider)).Select(static m => m.Stream).ToList();
        Assert.Contains($"{EventRegistry.NameOf(typeof(Order))}:{order.Id}", streams);
        Assert.Contains(null, streams);
    }

    [Fact]
    public async Task An_event_named_by_its_Event_attribute_is_stored_under_that_name_and_runs()
    {
        var provider = Build(static _ => { });
        await Save(provider, Order.PlaceRaisingAll(new Stamped(7)));

        var stored = Assert.Single(await Rows(provider));
        await Processor(provider).RunCycleAsync(CancellationToken.None);

        Assert.Equal("outbox.tests.stamped", stored.Type);
        Assert.Equal([7], _log.Ran);
    }

    [Fact]
    public void A_row_stored_under_the_events_type_name_before_it_took_an_Event_name_still_reads()
    {
        _ = EventRegistry.DurableHandlersOf(typeof(Stamped));

        var e = OutboxSerializerRegistry.Deserialize(EventRegistry.NameOf(typeof(Stamped)), """{"number":3}""");

        Assert.Equal(new Stamped(3), e);
    }

    [Fact]
    public void A_durable_handler_commits_with_its_mark_by_default()
    {
        var options = new OutboxOptions();

        var inTransaction = options.HandlerInTransaction;

        Assert.True(inTransaction);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(4, 8)]
    [InlineData(20, 60)]
    public void A_retry_waits_twice_as_long_after_each_failure_up_to_the_cap(int attempt, int seconds)
    {
        var wait = Backoff.After(attempt, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1), jitter: 0);

        Assert.Equal(TimeSpan.FromSeconds(seconds), wait);
    }

    [Fact]
    public void A_retrys_wait_moves_by_at_most_a_fifth_either_way()
    {
        var waits = Enumerable.Range(0, 200).Select(static _ => Backoff.After(3, TimeSpan.FromSeconds(10), TimeSpan.FromHours(1))).ToList();

        Assert.All(waits, static w => Assert.InRange(w, TimeSpan.FromSeconds(32), TimeSpan.FromSeconds(48)));
        Assert.True(waits.Distinct().Count() > 1);
    }

    private ServiceProvider Build(Action<OutboxOptions> configure)
    {
        var database = new InMemorySqlite();
        _databases.Add(database);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(_log);
        services.AddSingleton(new ShippingLog());
        services.AddRaskEvents();
        services.AddRaskOutbox<OutboxDbContext>(configure);
        services.AddDbContextFactory<OutboxDbContext>((sp, o) => o
            .UseSqlite(database.ConnectionString)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));

        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        using var db = provider.GetRequiredService<IDbContextFactory<OutboxDbContext>>().CreateDbContext();
        db.Database.EnsureCreated();
        return provider;
    }

    private static OutboxProcessor<OutboxDbContext> Processor(ServiceProvider provider) =>
        provider.GetServices<IHostedService>().OfType<OutboxProcessor<OutboxDbContext>>().Single();

    private static Task<OutboxDbContext> NewContext(ServiceProvider provider) =>
        provider.GetRequiredService<IDbContextFactory<OutboxDbContext>>().CreateDbContextAsync();

    private static async Task Save(ServiceProvider provider, Order order)
    {
        await using var db = await NewContext(provider);
        db.Orders.Add(order);
        await db.SaveChangesAsync();
    }

    private static async Task<List<OutboxMessage>> Rows(ServiceProvider provider)
    {
        await using var db = await NewContext(provider);
        return await db.Set<OutboxMessage>().AsNoTracking().OrderBy(static m => m.Id).ToListAsync();
    }
}
