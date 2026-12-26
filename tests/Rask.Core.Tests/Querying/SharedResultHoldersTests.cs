using System.Runtime.CompilerServices;
using Rask.Core.Live;
using Rask.Core.Querying;

namespace Rask.Core.Tests.Querying;

/// <summary>
///     A shared result is held weakly: a query whose page went without leaving keeps nothing alive. These force the
///     holder that is gone — collected before the test asks — instead of leaving it to whenever the collector runs.
/// </summary>
public sealed class SharedResultHoldersTests
{
    private static readonly SharedKey Acme = new(null, Guid.Parse("0f3c8a51-6f1e-4c55-9d0e-1b2a3c4d5e6f"), "hu-HU", "hu-HU");
    private static readonly SharedKey Globex = new(null, Guid.Parse("7a9e2b10-3c4d-4e5f-8a6b-7c8d9e0f1a2b"), "hu-HU", "hu-HU");

    private sealed record TankRefilled;

    /// <summary>A query on an open page that reads again on <see cref="TankRefilled" />.</summary>
    private sealed class HearingQuery : ILiveQuery
    {
        public Component Owner => throw new NotSupportedException("never asked here");

        public bool Hears(object e) => e is TankRefilled;

        public void Outdated(long change, DateTimeOffset at)
        {
        }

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

    // Held by an object nothing references once this returns: the page that went without leaving.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static SharedResult HeldByAPageThatWent(SharedQuery query, SharedKey key) => query.Hold(key, new HearingQuery());

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void HeldByAPageThatWent(SharedResult result) => result.Hold(new HearingQuery());

    // What the code under test waits on — a collection — made now, so the holder that went is gone when it asks.
#pragma warning disable S1215 // the collection is the condition under test, forced rather than waited for
    private static void CollectThePagesThatWent()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
#pragma warning restore S1215

    [Fact]
    public void A_save_drops_the_result_only_the_pages_that_went_held_and_keeps_the_one_an_open_page_holds()
    {
        var query = new SharedQuery([typeof(TankRefilled)]);
        var open = new HearingQuery();
        var kept = query.Hold(Globex, open);
        HeldByAPageThatWent(query, Acme);
        CollectThePagesThatWent();

        query.Outdate(DateTimeOffset.UnixEpoch);

        Assert.Equal(1, query.Count);
        Assert.True(kept.IsHeld);
        GC.KeepAlive(open);
    }

    [Fact]
    public void An_event_is_heard_by_the_open_pages_query_and_not_by_the_one_that_went()
    {
        var query = new SharedQuery([typeof(TankRefilled)]);
        var open = new HearingQuery();
        var result = query.Hold(Acme, open);
        HeldByAPageThatWent(result);
        CollectThePagesThatWent();

        var heardBy = result.HeardBy(new TankRefilled());
        var heardOfSomethingElse = result.HeardBy(new object());

        Assert.True(heardBy);
        Assert.False(heardOfSomethingElse);
        GC.KeepAlive(open);
    }

    [Fact]
    public void A_result_whose_only_pages_went_hears_nothing()
    {
        var query = new SharedQuery([typeof(TankRefilled)]);
        var result = HeldByAPageThatWent(query, Acme);
        CollectThePagesThatWent();

        var heard = result.HeardBy(new TankRefilled());

        Assert.False(heard);
        Assert.False(result.IsHeld);
    }
}
