#pragma warning disable RASK014 // the test owns the root it re-renders; there is no parent to build it

namespace Rask.Core.Tests.Live;

/// <summary>Two rows under one key, <c>Fragment.Key(id)[Tr, Tr]</c>, move, come and go as one.</summary>
public sealed class KeyedPairTests
{
    [Fact]
    public void A_pair_that_goes_takes_both_its_rows_and_leaves_the_others_where_they_are()
    {
        var ledger = new Ledger { Ids = [1, 2, 3] };
        var browser = LiveBrowser.Open(ledger);
        var before = browser.Rows().ToArray();

        ledger.Ids = [1, 3];
        browser.Rerender();

        Assert.Equal([before[0], before[1], before[4], before[5]], browser.Rows());
    }

    [Fact]
    public void Pairs_that_change_places_keep_their_rows()
    {
        var ledger = new Ledger { Ids = [1, 2, 3] };
        var browser = LiveBrowser.Open(ledger);
        var before = browser.Rows().ToArray();

        ledger.Ids = [3, 1, 4, 2];
        browser.Rerender();

        var after = browser.Rows();
        Assert.Equal([before[4], before[5], before[0], before[1]], after.Take(4));
        Assert.Equal([before[2], before[3]], after.Skip(6));
    }

    private sealed class Ledger : Component
    {
        internal int[] Ids { get; set; } = [];

        protected override bool BypassRenderCache => true;

        protected override Component? Render() =>
            Table[Tbody[Ids.Select(id => Fragment.Key(id)[Tr[Td[$"entry {id}"]], Tr[Td[$"note {id}"]]])]];
    }
}
