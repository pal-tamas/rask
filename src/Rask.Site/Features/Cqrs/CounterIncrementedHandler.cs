using Rask.Cqrs;

namespace Rask.Site.Features;

public static class CounterIncrementedHandler
{
    [Immediate]
    static Task On(CounterIncremented e, CqrsCounterStore store)
    {
        store.Note($"🔔 count is now {e.Value}");
        return Task.CompletedTask;
    }
}
