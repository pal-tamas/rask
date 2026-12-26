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
