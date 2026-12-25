using Rask.Dashboard.Panels;
using Rask.Outbox;
using Rask.Values;

namespace Rask.Dashboard.Tests;

public sealed record CatalogueTicked(int Id) : IEvent;

/// <summary>What hears the ticks: registered here as the build registers an On(E) (this project runs no batteries generator).</summary>
public static class CatalogueTicks;

/// <summary>The Events tab: every handler the build registered, and each durable one's backlog in the outbox.</summary>
public sealed class EventsPageTests
{
    [Fact]
    public async Task The_catalogue_lists_each_handler_with_how_it_runs_and_its_waiting_rows()
    {
        using var events = EventTable.Isolate(withTheProcess: true);
        events.ReplaceDurableHandlers(typeof(CatalogueTicks), [(typeof(CatalogueTicked), typeof(CatalogueTicks), static (_, _, _) => Task.CompletedTask)]);
        events.ReplaceImmediateHandlers(typeof(CatalogueTicks), [(typeof(CatalogueTicked), typeof(CatalogueTicks), static (_, _, _) => Task.CompletedTask)]);
        await using var h = new DashboardHarness(Batteries.Outbox);
        var stored = $"{EventRegistry.NameOf(typeof(CatalogueTicks))}:{EventRegistry.NameOf(typeof(CatalogueTicked))}";
        await using (var db = h.NewContext())
        {
            db.Set<OutboxMessage>().Add(OutboxMessage.For("x", "{}", stored, Timestamp.At(h.Clock.GetUtcNow().AddMinutes(-5))));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var rows = (await h.Get<IEventsPanelReader>().Rows(TestContext.Current.CancellationToken))
            .Where(static r => r.Event == nameof(CatalogueTicked))
            .ToList();

        var durable = Assert.Single(rows, static r => r.Kind == "durable");
        Assert.Equal(nameof(CatalogueTicks), durable.Handler);
        Assert.Equal("Raise / Publish", durable.RaisedBy);
        Assert.Equal(1, durable.Pending);
        Assert.Equal(TimeSpan.FromMinutes(5), durable.Lag);
        var immediate = Assert.Single(rows, static r => r.Kind == "immediate");
        Assert.Equal(0, immediate.Pending);
    }
}
