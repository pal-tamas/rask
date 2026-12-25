namespace Rask;

/// <summary>
///     Where an event a dispatcher published meets the components of this process's live pages that handle it — a
///     component that implements <c>IEventHandler&lt;T&gt;</c>.
/// </summary>
/// <remarks>
///     Here, in Rask.Core, because every side reaches it: the events publish and install the generated
///     table of which component handles which event, Rask.Core tracks the mounted ones and runs each in its own
///     session, and Rask.Data holds a delivery back until its transaction commits.
/// </remarks>
internal static class LiveEvents
{
    private static readonly Lock Gate = new();
    private static readonly Dictionary<object, (Type Component, Type Event, Func<object, object, Task> Handle)[]> Groups = [];
    private static volatile Dictionary<Type, Listener[]> _byComponent = [];
    private static volatile HashSet<Type> _events = [];

    /// <summary>One event a component type handles, and how to hand it one.</summary>
    internal readonly record struct Listener(Type Event, Func<object, object, Task> Handle);

    /// <summary>Whether any component of the app handles an event: false, and mounting one asks nothing more.</summary>
    internal static bool Any => _byComponent.Count > 0;

    /// <summary>Every component of the app and each event it handles.</summary>
    internal static IEnumerable<(Type Component, Type Event)> All() =>
        _byComponent.SelectMany(static pair => pair.Value.Select(listener => (pair.Key, listener.Event)));

    /// <summary>Whether a component of the app handles <paramref name="eventType" />.</summary>
    internal static bool Handles(Type eventType) => _events.Contains(eventType);

    /// <summary>Hands an event to every mounted component that handles it, each in its own session.</summary>
    /// <remarks>
    ///     Set from the start, not on the first listener's mount: a publish made before any page has mounted one reaches
    ///     the shared results it outdates all the same, and finds no listener to hand it to.
    /// </remarks>
    internal static Action<object> Deliver { get; set; } = Rask.Core.Live.LiveListeners.Deliver;

    /// <summary>
    ///     Holds <c>work</c> until the transaction in progress commits — the commit awaits it — and drops it on a rollback;
    ///     false when no transaction is in progress. Set by Rask.Data.
    /// </summary>
    internal static Func<Func<Task>, bool>? DeferUntilCommit { get; set; }

    /// <summary>What <paramref name="component" /> handles, or null when it handles nothing.</summary>
    internal static Listener[]? Of(Type component) =>
        _byComponent.TryGetValue(component, out var listeners) ? listeners : null;

    /// <summary>Hands <paramref name="e" /> to the components that handle it — after the commit, inside a transaction.</summary>
    internal static void Publish(object e)
    {
        var deliver = Deliver;
        if (DeferUntilCommit?.Invoke(() =>
            {
                Heard(e, deliver);
                return Task.CompletedTask;
            }) == true)
        {
            return;
        }

        Heard(e, deliver);
    }

    private static void Heard(object e, Action<object> deliver)
    {
        Outdate(e);
        deliver(e);
    }

    /// <summary>
    ///     Runs <paramref name="reach" />, which hands published events to pages, now — or, inside a transaction, once it
    ///     commits, never on a rollback. Completes at once when held: the commit is what awaits it.
    /// </summary>
    /// <param name="reach">The delivery.</param>
    /// <returns>The delivery, or a completed task when the transaction holds it.</returns>
    internal static Task AfterCommit(Func<Task> reach) =>
        DeferUntilCommit?.Invoke(reach) == true ? Task.CompletedTask : reach();

    /// <summary>
    ///     The tenants' shared results a query reads again on <paramref name="e" />, outdated before any page is handed it,
    ///     for every session at once: a page handed the event next, or one opening before its session is, must not be
    ///     handed the result read before it (TA, 2026-12-19).
    /// </summary>
    /// <param name="e">The event published.</param>
    internal static void Outdate(object e) => Rask.Core.Querying.SharedQueries.Published(e, Clock.Now);

    /// <summary>Installs one assembly's whole table (generated), replacing what it installed before.</summary>
    internal static void Replace(object group, (Type Component, Type Event, Func<object, object, Task> Handle)[] listeners)
    {
        lock (Gate)
        {
            Groups[group] = listeners;
            _byComponent = Groups.Values
                .SelectMany(static l => l)
                .GroupBy(static l => l.Component)
                .ToDictionary(static g => g.Key, static g => g.Select(static l => new Listener(l.Event, l.Handle)).ToArray());
            _events = [.. Groups.Values.SelectMany(static l => l).Select(static l => l.Event)];
        }
    }
}
