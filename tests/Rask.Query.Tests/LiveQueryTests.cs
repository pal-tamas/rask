using Microsoft.Extensions.DependencyInjection;
using Rask.Cqrs;

namespace Rask.Querying.Tests;

/// <summary>A stand-in for a Rask.Data aggregate: only its name travels in a <see cref="DataChanged" />.</summary>
public sealed class Order;

public sealed class Customer;

/// <summary>A message query that says what it reads, the read-side mirror of <c>[Invalidates]</c>.</summary>
[Live(typeof(Order))]
public sealed record GetLiveOrders(int Page) : IQuery<string>;

/// <summary>The same query without the declaration: keyed by itself, so no write can reach it.</summary>
public sealed record GetQuietOrders(int Page) : IQuery<string>;

/// <summary>
///     A live query refetches when anything in the process writes what it reads, not only when this session does —
///     declared once where the query is, never at the call site.
/// </summary>
public sealed class LiveQueryTests
{
    private static readonly QueryOptions Keep = new() { StaleTime = TimeSpan.FromHours(1) };

    [Fact]
    public async Task A_query_keyed_by_its_entity_is_live_with_nothing_declared()
    {
        var (client, dispatcher, clock) = Session();
        var fetches = 0;
        var query = client.Query(QueryKey.For<Order>(), Counting(() => fetches++), Keep);
        await Settled(query);
        var before = fetches;

        await Changed(dispatcher, clock, typeof(Order));

        await WaitFor.True(() => fetches > before);
    }

    [Fact]
    public async Task A_message_query_is_live_when_it_declares_what_it_reads()
    {
        var (client, dispatcher, clock) = Session();
        var query = client.Query(new GetLiveOrders(1), Keep);
        await Settled(query);
        var before = dispatcher.QueryCountFor<GetLiveOrders>();

        await Changed(dispatcher, clock, typeof(Order));

        await WaitFor.True(() => dispatcher.QueryCountFor<GetLiveOrders>() > before);
    }

    [Fact]
    public async Task A_message_query_that_declares_nothing_is_not_live()
    {
        // The honest half of the rule: a message query is keyed by ITSELF, so a write cannot know it reads orders.
        // It stays exactly as it was rather than guessing — the same reason a command states [Invalidates].
        var (client, dispatcher, clock) = Session();
        var query = client.Query(new GetQuietOrders(1), Keep);
        await Settled(query);
        var before = dispatcher.QueryCountFor<GetQuietOrders>();

        await Changed(dispatcher, clock, typeof(Order));

        await Task.Delay(150, TestContext.Current.CancellationToken);
        Assert.Equal(before, dispatcher.QueryCountFor<GetQuietOrders>());
    }

    [Fact]
    public async Task A_live_query_ignores_a_write_to_another_entity()
    {
        var (client, dispatcher, clock) = Session();
        var fetches = 0;
        var query = client.Query(QueryKey.For<Order>(), Counting(() => fetches++), Keep);
        await Settled(query);
        var before = fetches;

        await Changed(dispatcher, clock, typeof(Customer));

        await Task.Delay(150, TestContext.Current.CancellationToken);
        Assert.Equal(before, fetches);
    }

    [Fact]
    public async Task A_live_query_ignores_the_change_it_is_replayed_when_it_opens()
    {
        var (client, dispatcher, clock) = Session();
        var fetches = 0;
        var query = client.Query(QueryKey.For<Order>(), Counting(() => fetches++), Keep);
        await Settled(query);
        var before = fetches;

        // A subscription starts with the last value published. That write happened before this listener existed,
        // so the fetch that brought the page up already reflects it: acting on it would cost a second request.
        await dispatcher.Publish(
            new DataChanged(typeof(Order).FullName!, clock.GetUtcNow() - TimeSpan.FromMinutes(1)), TestContext.Current.CancellationToken);

        await Task.Delay(150, TestContext.Current.CancellationToken);
        Assert.Equal(before, fetches);
    }

    [Fact]
    public async Task A_live_query_read_since_a_change_committed_does_not_read_it_again()
    {
        var (client, dispatcher, clock) = Session();
        var fetches = 0;
        var query = client.Query(QueryKey.For<Order>(), Counting(() => fetches++), Keep);
        await Settled(query);
        var committed = clock.GetUtcNow() + TimeSpan.FromSeconds(1);
        clock.Advance(TimeSpan.FromMinutes(1));
        client.Invalidate<Order>();
        await WaitFor.True(() => fetches == 2);

        // The writing session's own save: it refetched through IDataChanges, then hears the save announced to all.
        await dispatcher.Publish(new DataChanged(typeof(Order).FullName!, committed), TestContext.Current.CancellationToken);

        await Task.Delay(150, TestContext.Current.CancellationToken);
        Assert.Equal(2, fetches);
    }

    // The writing session hears its own save twice — announced to the process, and told by its own IDataChanges — in
    // whatever order the threads run them. Neither order may fetch twice: with an in-memory fetch the first one had already
    // landed when the second arrived, so the second fetched again (BrowserDataTests, 3 fetches where it counts 2).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_save_heard_both_ways_refetches_once_whichever_arrives_first(bool announcedFirst)
    {
        var (client, dispatcher, clock) = Session();
        var fetches = 0;
        var query = client.Query(QueryKey.For<Order>(), Counting(() => fetches++), Keep);
        await Settled(query);
        var change = SavedChange.Next(clock.GetUtcNow() + TimeSpan.FromSeconds(1));

        await (announcedFirst ? Announced(dispatcher, change) : Told(client, change));
        await WaitFor.True(() => fetches == 2);
        await (announcedFirst ? Told(client, change) : Announced(dispatcher, change));
        await Task.Delay(150, TestContext.Current.CancellationToken);

        Assert.Equal(2, fetches);
    }

    [Fact]
    public async Task The_next_save_refetches_again_after_one_heard_both_ways()
    {
        var (client, dispatcher, clock) = Session();
        var fetches = 0;
        var query = client.Query(QueryKey.For<Order>(), Counting(() => fetches++), Keep);
        await Settled(query);
        var first = SavedChange.Next(clock.GetUtcNow() + TimeSpan.FromSeconds(1));
        await Announced(dispatcher, first);
        await WaitFor.True(() => fetches == 2);
        await Told(client, first);
        var next = SavedChange.Next(clock.GetUtcNow() + TimeSpan.FromSeconds(2));

        await Told(client, next);
        await WaitFor.True(() => fetches == 3);

        Assert.Equal(3, fetches);
    }

    [Fact]
    public async Task A_key_that_names_no_type_is_not_live()
    {
        var (client, dispatcher, clock) = Session();
        var fetches = 0;
        var query = client.Query("just-a-name", Counting(() => fetches++), Keep);
        await Settled(query);
        var before = fetches;

        await Changed(dispatcher, clock, typeof(Order));

        await Task.Delay(150, TestContext.Current.CancellationToken);
        Assert.Equal(before, fetches);
    }

    [Fact]
    public async Task One_listener_serves_every_live_query_in_a_session()
    {
        var (client, dispatcher, _) = Session();

        client.Query(QueryKey.For<Order>("a"), Counting(() => { }), Keep);
        client.Query(QueryKey.For<Order>("b"), Counting(() => { }), Keep);
        client.Query(new GetLiveOrders(1), Keep);

        await WaitFor.True(() => dispatcher.SubscriberCount == 1);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(1, dispatcher.SubscriberCount);
    }

    [Fact]
    public async Task Two_live_queries_about_one_entity_both_refetch()
    {
        var (client, dispatcher, clock) = Session();
        var a = 0;
        var b = 0;
        var orders = client.Query(QueryKey.For<Order>("a"), Counting(() => a++), Keep);
        var archive = client.Query(QueryKey.For<Order>("b"), Counting(() => b++), Keep);
        await Settled(orders);
        await Settled(archive);
        var beforeA = a;
        var beforeB = b;

        await Changed(dispatcher, clock, typeof(Order));

        await WaitFor.True(() => a > beforeA && b > beforeB);
    }

    [Fact]
    public async Task A_session_whose_scope_ends_stops_refetching()
    {
        var dispatcher = new CountingDispatcher();
        var clock = new ManualClock(DateTimeOffset.UnixEpoch.AddYears(55));
        await using var services = new ServiceCollection()
            .AddSingleton<IDispatcher>(dispatcher)
            .AddSingleton<TimeProvider>(clock)
            .AddRaskQuery()
            .BuildServiceProvider();
        var scope = services.CreateAsyncScope();
        var fetches = 0;
        var query = scope.ServiceProvider.GetRequiredService<IQueryClient>()
            .Query(QueryKey.For<Order>(), Counting(() => fetches++), Keep);
        await Settled(query);
        var before = fetches;

        await scope.DisposeAsync();
        await Changed(dispatcher, clock, typeof(Order));

        await Task.Delay(150, TestContext.Current.CancellationToken);
        Assert.Equal(before, fetches);
    }

    private static Func<CancellationToken, Task<string>> Counting(Action onFetch) =>
        _ =>
        {
            onFetch();
            return Task.FromResult("value");
        };

    private static (IQueryClient Client, CountingDispatcher Dispatcher, ManualClock Clock) Session()
    {
        var dispatcher = new CountingDispatcher();
        var clock = new ManualClock(DateTimeOffset.UnixEpoch.AddYears(55));
        var services = new ServiceCollection()
            .AddSingleton<IDispatcher>(dispatcher)
            .AddSingleton<TimeProvider>(clock)
            .AddRaskQuery()
            .BuildServiceProvider();
        return (services.GetRequiredService<IQueryClient>(), dispatcher, clock);
    }

    // Published after the listener opened, which is what separates a real change from the replay above.
    private static Task Changed(CountingDispatcher dispatcher, ManualClock clock, Type entity) =>
        dispatcher.Publish(new DataChanged(entity.FullName!, clock.GetUtcNow() + TimeSpan.FromSeconds(1)));

    // A save announced to the whole process, numbered as the save that made it.
    private static Task Announced(CountingDispatcher dispatcher, SavedChange change) =>
        dispatcher.Publish(new DataChanged(typeof(Order).FullName!, change.At) { Change = change.Id }, TestContext.Current.CancellationToken);

    // A save told to the writing session itself: what Rask.Data's IDataChanges does, inside the save's notification.
    private static Task Told(IQueryClient client, SavedChange change)
    {
        using (change.Tell())
        {
            client.Invalidate(typeof(Order));
        }

        return Task.CompletedTask;
    }

    private static async Task Settled<T>(Query<T> query)
    {
        await WaitFor.True(() => query.Data is not null);

        // The listener opens on a background task; a publish before it has registered would reach nobody and the
        // test would fail for a reason that has nothing to do with being live.
        await Task.Delay(100);
    }
}
