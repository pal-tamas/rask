using EventInvoker = Rask.EventRegistry.EventInvoker;

namespace Rask;

/// <summary>
///     One table of who hears which event: the in-memory, durable and <see cref="ImmediateAttribute" /> handlers, and the
///     components of live pages that handle one.
/// </summary>
/// <remarks>
///     <para>
///         The process has one (<see cref="Process" />), which the generated per-assembly initializers fill through
///         <see cref="EventRegistry" /> — the handlers the code declares. A host reads the one it was built with (a DI
///         singleton: the process's, unless the flow that built it had a table of its own), and a test gets one of its
///         own (<see cref="Isolate" />) instead of adding to the process's under every test beside it.
///     </para>
///     <para>
///         <see cref="Current" /> is the one the work in progress reads: the flow's own, else its host's, else the
///         process's. While no flow and no host has a table of its own, that is one field read.
///     </para>
/// </remarks>
internal sealed class EventTable : IDisposable
{
    private static int _versions;

    // How many flows have a table of their own, and whether any host was built with one (sticky).
    private static int _flows;
    private static int _hostsOwn;

    private static readonly AsyncLocal<EventTable?> InFlow = new();

    private readonly Lock _lock = new();
    private readonly Dictionary<Type, EventInvoker> _manualEvents = [];

    // One entry per contributing assembly, keyed by that assembly's generated registry type.
    private readonly List<(object Key, (Type Type, EventInvoker Invoker)[] Items)> _eventGroups = [];

    // Durable handlers, per contributing assembly: (event type, (handler type, invoker)).
    private readonly List<(object Key, (Type Type, (Type Handler, EventInvoker Invoker) Invoker)[] Items)> _durableGroups = [];

    // [Immediate] handlers, per declaring type: (event type, (declaring type, invoker)).
    private readonly List<(object Key, (Type Type, (Type Handler, EventInvoker Invoker) Invoker)[] Items)> _immediateGroups = [];

    // The live pages' listeners, per contributing assembly.
    private readonly Dictionary<object, (Type Component, Type Event, Func<object, object, Task> Handle)[]> _listenerGroups = [];

    private readonly EventTable? _previous;
    private readonly bool _isolated;
    private int _disposed;

    // The flattened dispatch tables. Rebuilt under the lock and installed in a single store, so a
    // dispatch in flight observes either the complete old table or the complete new one.
    private volatile Dictionary<Type, EventInvoker> _events = [];
    private volatile DurableTable _durable = DurableTable.Empty;
    private volatile Dictionary<Type, EventInvoker[]> _immediate = [];
    private volatile Dictionary<Type, LiveEvents.Listener[]> _byComponent = [];
    private volatile HashSet<Type> _listened = [];
    private int _version = Interlocked.Increment(ref _versions);

    private EventTable()
    {
    }

    private EventTable(EventTable? previous)
    {
        _previous = previous;
        _isolated = true;
    }

    /// <summary>The process's table: what the code declares.</summary>
    internal static EventTable Process { get; } = new();

    /// <summary>The table the work in progress reads: the flow's, else its host's, else the process's.</summary>
    internal static EventTable Current
    {
        get
        {
            if ((Volatile.Read(ref _flows) | Volatile.Read(ref _hostsOwn)) == 0)
            {
                return Process;
            }

            return InFlow.Value
                   ?? Ambient.Services?.GetService(typeof(EventTable)) as EventTable
                   ?? Process;
        }
    }

    /// <summary>
    ///     Changes whenever a handler, a listener or a durable handler is installed or taken away — drawn from one
    ///     sequence for every table, so no two tables, nor two states of one, share a value.
    /// </summary>
    internal int Version => Volatile.Read(ref _version);

    /// <summary>
    ///     The table a host being built now reads — the building flow's own, else the process's — counted when it is not
    ///     the process's, so the reads of the process start to look for the host's.
    /// </summary>
    internal static EventTable ForHost()
    {
        var table = InFlow.Value ?? Process;
        if (!ReferenceEquals(table, Process))
        {
            Volatile.Write(ref _hostsOwn, 1);
        }

        return table;
    }

    /// <summary>
    ///     A table of the calling flow's own — the test that calls it, what it awaits and the hosts it builds — until it is
    ///     disposed: empty, or holding what the process's holds now when <paramref name="withTheProcess" />.
    /// </summary>
    /// <remarks>Not async, so it binds the flow of whatever calls it: a test method, or a test class's constructor.</remarks>
    internal static EventTable Isolate(bool withTheProcess = false)
    {
        var table = new EventTable(InFlow.Value);
        if (withTheProcess)
        {
            Process.CopyInto(table);
        }

        InFlow.Value = table;
        Interlocked.Increment(ref _flows);
        return table;
    }

    /// <summary>Ends an isolated table: the flow reads what it read before.</summary>
    public void Dispose()
    {
        if (!_isolated || Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        InFlow.Value = _previous;
        Interlocked.Decrement(ref _flows);
    }

    /// <summary>Whether anything here hears <paramref name="eventType" />: a handler, a durable one, or a live page's component.</summary>
    internal bool IsHandled(Type eventType) =>
        _durable.ByEvent.ContainsKey(eventType) || _events.ContainsKey(eventType) || _immediate.ContainsKey(eventType) ||
        _listened.Contains(eventType);

    /// <summary>Maps an event type to its fan-out invoker.</summary>
    internal void RegisterEvent(Type eventType, EventInvoker invoker)
    {
        ArgumentNullException.ThrowIfNull(eventType);
        ArgumentNullException.ThrowIfNull(invoker);
        lock (_lock)
        {
            _manualEvents[eventType] = invoker;
            RebuildEvents();
        }
    }

    /// <summary>Installs <paramref name="listeners" /> as the complete set of live-page components owned by <paramref name="groupKey" />.</summary>
    internal void ReplaceListeners(object groupKey, (Type Component, Type Event, Func<object, object, Task> Handle)[] listeners)
    {
        ArgumentNullException.ThrowIfNull(groupKey);
        ArgumentNullException.ThrowIfNull(listeners);
        lock (_lock)
        {
            _listenerGroups[groupKey] = listeners;
            RebuildListeners();
            Changed();
        }
    }

    /// <summary>Installs <paramref name="registrations" /> as the complete set of event invokers owned by <paramref name="groupKey" />.</summary>
    internal void ReplaceEvents(object groupKey, IEnumerable<(Type Type, EventInvoker Invoker)> registrations)
    {
        ArgumentNullException.ThrowIfNull(groupKey);
        ArgumentNullException.ThrowIfNull(registrations);

        var items = registrations as (Type Type, EventInvoker Invoker)[] ?? registrations.ToArray();
        lock (_lock)
        {
            if (ReplaceGroup(_eventGroups, groupKey, items))
            {
                RebuildEvents();
            }
        }
    }

    /// <summary>Installs <paramref name="registrations" /> as the complete set of durable handlers owned by <paramref name="groupKey" />.</summary>
    internal void ReplaceDurableHandlers(
        object groupKey, IEnumerable<(Type EventType, Type HandlerType, EventInvoker Invoker)> registrations)
    {
        ArgumentNullException.ThrowIfNull(groupKey);
        ArgumentNullException.ThrowIfNull(registrations);

        var items = registrations.Select(static r => (r.EventType, (r.HandlerType, r.Invoker))).ToArray();
        lock (_lock)
        {
            if (ReplaceGroup(_durableGroups, groupKey, items))
            {
                _durable = DurableTable.From(_durableGroups.SelectMany(static g => g.Items));
                Changed();
            }
        }
    }

    /// <summary>Installs <paramref name="registrations" /> as the complete set of immediate handlers owned by <paramref name="groupKey" />.</summary>
    internal void ReplaceImmediateHandlers(
        object groupKey, IEnumerable<(Type EventType, Type HandlerType, EventInvoker Invoker)> registrations)
    {
        ArgumentNullException.ThrowIfNull(groupKey);
        ArgumentNullException.ThrowIfNull(registrations);

        var items = registrations.Select(static r => (r.EventType, (r.HandlerType, r.Invoker))).ToArray();
        lock (_lock)
        {
            if (ReplaceGroup(_immediateGroups, groupKey, items))
            {
                RebuildImmediate();
                Changed();
            }
        }
    }

    /// <summary>Every handler of every event here — durable, immediate and page — unordered.</summary>
    internal List<EventSubscriber> Subscribers()
    {
        lock (_lock)
        {
            return
            [
                .. _durableGroups.SelectMany(static g => g.Items).Select(static i => new EventSubscriber(
                    i.Type, i.Invoker.Handler, "durable", EventRegistry.DurableNameOf(i.Invoker.Handler, i.Type))),
                .. _immediateGroups.SelectMany(static g => g.Items).Select(static i => new EventSubscriber(i.Type, i.Invoker.Handler, "immediate", null)),
                .. _byComponent.SelectMany(static pair => pair.Value.Select(listener => new EventSubscriber(listener.Event, pair.Key, "page", null))),
            ];
        }
    }

    internal EventInvoker[] ImmediateHandlersOf(Type eventType) =>
        _immediate.TryGetValue(eventType, out var handlers) ? handlers : [];

    internal IReadOnlyList<string> DurableHandlersOf(Type eventType) =>
        _durable.ByEvent.TryGetValue(eventType, out var names) ? names : [];

    internal bool HasDurableHandlers => _durable.ByHandler.Count > 0;

    internal EventInvoker? FindDurableHandler(string handler) =>
        _durable.ByHandler.TryGetValue(handler, out var invoker) ? invoker : null;

    internal Type? FindDurableEvent(string name) =>
        _durable.EventsByName.TryGetValue(name, out var type) ? type : null;

    internal EventInvoker? FindEventInvoker(Type eventType) =>
        _events.TryGetValue(eventType, out var invoker) ? invoker : null;

    /// <summary>Whether any live-page component here handles an event.</summary>
    internal bool AnyListener => _byComponent.Count > 0;

    /// <summary>Every live-page component here and each event it handles.</summary>
    internal IEnumerable<(Type Component, Type Event)> Listeners() =>
        _byComponent.SelectMany(static pair => pair.Value.Select(listener => (pair.Key, listener.Event)));

    /// <summary>Whether a live-page component here handles <paramref name="eventType" />.</summary>
    internal bool Listens(Type eventType) => _listened.Contains(eventType);

    /// <summary>What <paramref name="component" /> handles, or null when it handles nothing.</summary>
    internal LiveEvents.Listener[]? ListenersOf(Type component) =>
        _byComponent.TryGetValue(component, out var listeners) ? listeners : null;

    // Caller holds _lock. Returns false when the group's contribution is unchanged, so an unrelated hot
    // reload — which re-runs every RefreshAll() — does not rebuild a table nothing changed in. The
    // invokers are static lambdas, so a regenerated set compares equal when the handlers are unchanged.
    private static bool ReplaceGroup<TInvoker>(
        List<(object Key, (Type Type, TInvoker Invoker)[] Items)> groups,
        object groupKey,
        (Type Type, TInvoker Invoker)[] items)
    {
        for (var i = 0; i < groups.Count; i++)
        {
            if (!ReferenceEquals(groups[i].Key, groupKey))
            {
                continue;
            }

            if (groups[i].Items.AsSpan().SequenceEqual(items))
            {
                return false;
            }

            groups[i] = (groupKey, items);
            return true;
        }

        groups.Add((groupKey, items));
        return true;
    }

    private void Changed() => Volatile.Write(ref _version, Interlocked.Increment(ref _versions));

    // Caller holds _lock.
    private void RebuildEvents()
    {
        var map = new Dictionary<Type, EventInvoker>();
        foreach (var (_, items) in _eventGroups)
        {
            foreach (var (type, invoker) in items)
            {
                map[type] = invoker;
            }
        }

        foreach (var (type, invoker) in _manualEvents)
        {
            map[type] = invoker;
        }

        _events = map;
        Changed();
    }

    // Caller holds _lock.
    private void RebuildImmediate() =>
        _immediate = _immediateGroups
            .SelectMany(static g => g.Items)
            .GroupBy(static i => i.Type)
            .ToDictionary(static g => g.Key, static g => g.Select(static i => i.Invoker.Invoker).ToArray());

    // Caller holds _lock.
    private void RebuildListeners()
    {
        _byComponent = _listenerGroups.Values
            .SelectMany(static l => l)
            .GroupBy(static l => l.Component)
            .ToDictionary(static g => g.Key, static g => g.Select(static l => new LiveEvents.Listener(l.Event, l.Handle)).ToArray());
        _listened = [.. _listenerGroups.Values.SelectMany(static l => l).Select(static l => l.Event)];
    }

    private void CopyInto(EventTable table)
    {
        lock (_lock)
        {
            lock (table._lock)
            {
                foreach (var (type, invoker) in _manualEvents)
                {
                    table._manualEvents[type] = invoker;
                }

                table._eventGroups.AddRange(_eventGroups);
                table._durableGroups.AddRange(_durableGroups);
                table._immediateGroups.AddRange(_immediateGroups);
                foreach (var (key, listeners) in _listenerGroups)
                {
                    table._listenerGroups[key] = listeners;
                }

                table.RebuildEvents();
                table._durable = DurableTable.From(table._durableGroups.SelectMany(static g => g.Items));
                table.RebuildImmediate();
                table.RebuildListeners();
            }
        }
    }

    // The flattened durable lookups, built together and installed in one store.
    private sealed record DurableTable(
        Dictionary<Type, string[]> ByEvent,
        Dictionary<string, EventInvoker> ByHandler,
        Dictionary<string, Type> EventsByName)
    {
        public static readonly DurableTable Empty = new([], new(StringComparer.Ordinal), new(StringComparer.Ordinal));

        public static DurableTable From(IEnumerable<(Type Type, (Type Handler, EventInvoker Invoker) Invoker)> items)
        {
            var byEvent = new Dictionary<Type, List<string>>();
            var byHandler = new Dictionary<string, EventInvoker>(StringComparer.Ordinal);
            var eventsByName = new Dictionary<string, Type>(StringComparer.Ordinal);
            foreach (var (eventType, (handlerType, invoker)) in items)
            {
                // Keyed by handler AND event: one class may handle two events durably, and each is its own row.
                var name = EventRegistry.DurableNameOf(handlerType, eventType);
                if (!byEvent.TryGetValue(eventType, out var names))
                {
                    byEvent[eventType] = names = [];
                }

                names.Add(name);
                byHandler[name] = invoker;

                // Read back by the stable name it is stored under, and by its full type name: a row stored before the
                // event took an [Event] name still carries that one.
                eventsByName[EventRegistry.NameOf(eventType)] = eventType;
                eventsByName[EventRegistry.EventNameOf(eventType)] = eventType;
            }

            return new DurableTable(byEvent.ToDictionary(static p => p.Key, static p => p.Value.ToArray()), byHandler, eventsByName);
        }
    }
}
