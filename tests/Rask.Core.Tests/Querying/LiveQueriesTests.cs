#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Live;
using Rask.Core.Querying;

namespace Rask.Core.Tests.Querying;

/// <summary>Runs alone: it counts the queries the process holds, which every page of a test beside it changes.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LiveQueriesCollection
{
    public const string Name = "LiveQueries";
}

/// <summary>The queries of the process's open pages, held weakly: one whose page went without unmounting.</summary>
[Collection(LiveQueriesCollection.Name)]
public sealed class LiveQueriesTests
{
    [Fact]
    public void A_query_whose_page_went_without_unmounting_is_counted_out_once_when_a_list_finds_it_gone()
    {
        var before = LiveQueries.Count;
        Gone();
        var kept = new Query();
        LiveQueries.Add(kept, [typeof(Tank), typeof(Pump)]);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        // Both lists hold the gone one: the first to find it counts it out, the second only lets it go.
        LiveQueries.Remove(kept, [typeof(Tank), typeof(Pump)]);

        Assert.Equal(before, LiveQueries.Count);
        Assert.Empty(LiveQueries.Reading([typeof(Tank), typeof(Pump)]));
    }

    [Fact]
    public void A_save_in_one_hosts_work_reads_that_hosts_queries_again_and_not_anothers()
    {
        using var first = new ServiceCollection().AddSingleton<LiveQueryTable>().BuildServiceProvider();
        using var second = new ServiceCollection().AddSingleton<LiveQueryTable>().BuildServiceProvider();
        var inFirst = new Query();
        var inSecond = new Query();
        using (Ambient.Enter(first))
        {
            LiveQueries.Add(inFirst, [typeof(Tank)]);
        }

        using (Ambient.Enter(second))
        {
            LiveQueries.Add(inSecond, [typeof(Tank)]);
        }

        QueryChanges.Saved([typeof(Tank)], QueryChanges.Next(), Clock.Now, LiveQueries.TableOf(first));
        LiveQueries.Remove(inFirst, [typeof(Tank)]);
        LiveQueries.Remove(inSecond, [typeof(Tank)]);

        Assert.Equal((1, 0), (inFirst.Outdates, inSecond.Outdates));
    }

    [Fact]
    public void A_save_of_a_test_database_reaches_its_own_pages_and_the_hosts_that_opened_it()
    {
        using var opened = new ServiceCollection().AddSingleton<LiveQueryTable>().BuildServiceProvider();
        using var other = new ServiceCollection().AddSingleton<LiveQueryTable>().BuildServiceProvider();
        var database = new LiveQueryTable();
        Query own = new(), inOpened = new(), inOther = new();
        database.Add(own, [typeof(Tank)]);
        Hold(opened, inOpened);
        Hold(other, inOther);
        using (Ambient.Enter(opened))
        {
            database.Opening();
            database.Opening();
        }

        QueryChanges.Saved([typeof(Tank)], QueryChanges.Next(), Clock.Now, database);
        Release(own, inOpened, inOther);

        Assert.Equal((1, 1, 0), (own.Outdates, inOpened.Outdates, inOther.Outdates));
    }

    [Fact]
    public void A_save_of_a_database_the_whole_process_is_pointed_at_reaches_every_page()
    {
        using var host = new ServiceCollection().AddSingleton<LiveQueryTable>().BuildServiceProvider();
        var database = new LiveQueryTable { IsWholeProcess = true };
        Query inHost = new(), inNone = new();
        Hold(host, inHost);
        LiveQueries.Process.Add(inNone, [typeof(Tank)]);

        QueryChanges.Saved([typeof(Tank)], QueryChanges.Next(), Clock.Now, database);
        Release(inHost, inNone);

        Assert.Equal((1, 1), (inHost.Outdates, inNone.Outdates));
    }

    [Fact]
    public void A_host_s_save_through_a_test_database_reaches_the_host_s_pages_and_the_database_s()
    {
        using var host = new ServiceCollection().AddSingleton<LiveQueryTable>().BuildServiceProvider();
        var database = new LiveQueryTable();
        Query inHost = new(), own = new();
        Hold(host, inHost);
        database.Add(own, [typeof(Tank)]);

        using (Ambient.Enter(host))
        {
            QueryChanges.Saved([typeof(Tank)], QueryChanges.Next(), Clock.Now, database);
        }

        Release(inHost, own);

        Assert.Equal((1, 1), (inHost.Outdates, own.Outdates));
    }

    [Fact]
    public void A_save_of_a_container_wired_by_hand_reaches_every_page_but_a_test_database_s()
    {
        using var host = new ServiceCollection().AddSingleton<LiveQueryTable>().BuildServiceProvider();
        var (wired, test) = (new LiveQueryTable { IsLoose = true }, new LiveQueryTable { IsTestDatabase = true });
        Query inHost = new(), inTest = new();
        Hold(host, inHost);
        test.Add(inTest, [typeof(Tank)]);

        QueryChanges.Saved([typeof(Tank)], QueryChanges.Next(), Clock.Now, wired);
        Release(inHost, inTest);

        Assert.Equal((1, 0), (inHost.Outdates, inTest.Outdates));
    }

    [Fact]
    public void A_page_that_nothing_says_the_database_of_hears_a_host_s_save()
    {
        using var host = new ServiceCollection().AddSingleton<LiveQueryTable>().BuildServiceProvider();
        var inNone = new Query();
        LiveQueries.Process.Add(inNone, [typeof(Tank)]);

        using (Ambient.Enter(host))
        {
            QueryChanges.Saved([typeof(Tank)], QueryChanges.Next(), Clock.Now, LiveQueries.TableOf(host));
        }

        Release(inNone);

        Assert.Equal(1, inNone.Outdates);
    }

    private static void Hold(IServiceProvider host, Query query)
    {
        using (Ambient.Enter(host))
        {
            LiveQueries.Add(query, [typeof(Tank)]);
        }
    }

    private static void Release(params Query[] queries)
    {
        foreach (var query in queries)
        {
            LiveQueries.Remove(query, [typeof(Tank)]);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Gone() => LiveQueries.Add(new Query(), [typeof(Tank), typeof(Pump)]);

    private sealed record Tank;

    private sealed record Pump;

    private sealed class Query : ILiveQuery
    {
        public Component Owner { get; } = new Blank();

        public bool Hears(object e) => false;

        public int Outdates { get; private set; }

        public void Outdated(long change, DateTimeOffset at) => Outdates++;

        public void Forget()
        {
        }

        public void Leave()
        {
        }

        public Task Reload() => Task.CompletedTask;

        public Task Heard(DateTimeOffset at) => Task.CompletedTask;

        public Task ReadOwed() => Task.CompletedTask;

        public object? Shown => null;

        public long ShownAt => 0;

        public IReadOnlyList<ShownNote>? Notes => null;

        public void Note(ShownNote note)
        {
            // Nothing is shown here: no page reads through it.
        }
    }

    private sealed class Blank : Component;
}
