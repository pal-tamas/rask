using System.Collections.Concurrent;
using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;

namespace Rask;

/// <summary>
/// The reflection-free dispatch table. Populated at module load by the code the Rask batteries source
/// generator emits (a <c>[ModuleInitializer]</c> per assembly that contains handlers), then read by
/// <see cref="LocalEvents"/> at dispatch time and by <c>AddRaskEvents</c> at registration time. Every
/// entry is a compile-time closed-generic delegate, so no runtime reflection or assembly scanning
/// occurs. This type is public only so generated code can call into it; you do not use it directly.
/// </summary>
public static class EventRegistry
{
    /// <summary>Invokes every handler for an event.</summary>
    public delegate Task EventInvoker(IServiceProvider provider, object e, CancellationToken cancellationToken);

    // The stored name of each event asked about, read off its [Event] once.
    private static readonly ConcurrentDictionary<Type, string> _eventNames = new();

    private static readonly ConcurrentQueue<Action<IServiceCollection, ServiceLifetime>> Registrations = new();

    /// <summary>Changes whenever a handler, a listener or a durable handler is installed or taken away.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static int Version => EventTable.Current.Version;

    /// <summary>
    ///     Whether anything in this process hears <paramref name="eventType" />: a handler run in memory, a durable one, or
    ///     a component of an open page. A save raises an aggregate's lifecycle event only then.
    /// </summary>
    /// <param name="eventType">The event's concrete type.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static bool IsHandled(Type eventType)
    {
        ArgumentNullException.ThrowIfNull(eventType);
        return EventTable.Current.IsHandled(eventType);
    }

    /// <summary>Maps an event type to its fan-out invoker.</summary>
    public static void RegisterEvent(Type eventType, EventInvoker invoker)
    {
        EventTable.Process.RegisterEvent(eventType, invoker);
    }

    /// <summary>
    ///     Installs <paramref name="listeners" /> as the complete set of components owned by
    ///     <paramref name="groupKey" /> that implement <see cref="IEventHandler{TEvent}" />: each runs once per open page
    ///     that has it mounted, in that page's session, when its event is published. Generated; never a DI service.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void ReplaceListeners(
        object groupKey,
        IEnumerable<(Type Component, Type Event, Func<object, IEvent, Task> Handle)> listeners)
    {
        ArgumentNullException.ThrowIfNull(groupKey);
        ArgumentNullException.ThrowIfNull(listeners);

        EventTable.Process.ReplaceListeners(groupKey, listeners
            .Select(static l => (l.Component, l.Event, (Func<object, object, Task>)((component, e) => l.Handle(component, (IEvent)e))))
            .ToArray());
    }

    /// <summary>
    ///     Installs <paramref name="registrations" /> as the complete set of event invokers owned by
    ///     <paramref name="groupKey" />. Generated per-assembly initializers call this with their own
    ///     <c>typeof(__RaskCqrsRegistry)</c>, so re-running one under hot reload swaps that assembly's
    ///     table rather than merging into it — deleting the last handler of an event stops running it, instead of
    ///     silently keeping the invoker built from the old IL.
    /// </summary>
    public static void ReplaceEvents(
        object groupKey,
        IEnumerable<(Type Type, EventInvoker Invoker)> registrations)
    {
        EventTable.Process.ReplaceEvents(groupKey, registrations);
    }

    /// <summary>
    ///     Installs <paramref name="registrations" /> as the complete set of <see cref="IDurableHandler{TEvent}" />s
    ///     owned by <paramref name="groupKey" />: each event type, the handler, and the invoker that runs that one
    ///     handler. The same per-assembly swap as <see cref="ReplaceEvents" />.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void ReplaceDurableHandlers(
        object groupKey,
        IEnumerable<(Type EventType, Type HandlerType, EventInvoker Invoker)> registrations)
    {
        EventTable.Process.ReplaceDurableHandlers(groupKey, registrations);
    }

    /// <summary>
    ///     Installs <paramref name="registrations" /> as the complete set of <see cref="ImmediateAttribute" /> handlers owned
    ///     by <paramref name="groupKey" />: each runs in memory when its event is published, after the commit that raised it.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void ReplaceImmediateHandlers(
        object groupKey,
        IEnumerable<(Type EventType, Type HandlerType, EventInvoker Invoker)> registrations)
    {
        EventTable.Process.ReplaceImmediateHandlers(groupKey, registrations);
    }

    /// <summary>
    ///     Every handler of every event the loaded assemblies registered — durable, immediate and page — for the
    ///     dashboard's event catalogue. A durable one that runs as a job (<c>[Job]</c>) is listed as durable here: Rask.Jobs
    ///     knows which, and the dashboard asks it.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static IReadOnlyList<EventSubscriber> Subscribers()
    {
        var all = EventTable.Current.Subscribers();
        return [.. all.OrderBy(static s => NameOf(s.Event), StringComparer.Ordinal).ThenBy(static s => NameOf(s.Handler), StringComparer.Ordinal)];
    }

    /// <summary>The <see cref="ImmediateAttribute" /> handlers of <paramref name="eventType" />, none when it has none.</summary>
    internal static EventInvoker[] ImmediateHandlersOf(Type eventType) => EventTable.Current.ImmediateHandlersOf(eventType);

    /// <summary>
    ///     The names of the durable handlers of <paramref name="eventType" /> — what the outbox stores one row per —
    ///     or an empty list when it has none.
    /// </summary>
    /// <param name="eventType">The event's concrete type.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static IReadOnlyList<string> DurableHandlersOf(Type eventType)
    {
        ArgumentNullException.ThrowIfNull(eventType);
        return EventTable.Current.DurableHandlersOf(eventType);
    }

    /// <summary>Whether any loaded assembly declares an <see cref="IDurableHandler{TEvent}" /> — so the outbox is in use.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static bool HasDurableHandlers => EventTable.Current.HasDurableHandlers;

    /// <summary>The invoker that runs the durable handler stored as <paramref name="handler" />, or null.</summary>
    /// <param name="handler">A name from <see cref="DurableHandlersOf" />.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static EventInvoker? FindDurableHandler(string handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return EventTable.Current.FindDurableHandler(handler);
    }

    /// <summary>The event type stored as <paramref name="name" /> by <see cref="NameOf" />, when a durable handler takes it.</summary>
    /// <param name="name">The stored type name.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Type? FindDurableEvent(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return EventTable.Current.FindDurableEvent(name);
    }

    /// <summary>
    ///     The name a type is stored under: its full name, dot-separated even for a nested type (which is what Roslyn
    ///     writes), so a stored row and a generated registration agree.
    /// </summary>
    /// <param name="type">The event or handler type.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static string NameOf(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return (type.FullName ?? type.Name).Replace('+', '.');
    }

    /// <summary>
    ///     The name an event is stored under: its <see cref="EventAttribute" />'s, or <see cref="NameOf" /> without one.
    /// </summary>
    /// <param name="eventType">The event's concrete type.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static string EventNameOf(Type eventType)
    {
        ArgumentNullException.ThrowIfNull(eventType);
        return _eventNames.GetOrAdd(eventType, static type =>
            Attribute.GetCustomAttribute(type, typeof(EventAttribute), inherit: false) is EventAttribute { Name: { Length: > 0 } name }
                ? name
                : NameOf(type));
    }

    // What an outbox row names its handler by: the handler AND the event, since one class may handle two events durably.
    internal static string DurableNameOf(Type handlerType, Type eventType) => $"{NameOf(handlerType)}:{NameOf(eventType)}";

    /// <summary>Called by generated code to enqueue a handler's DI registration (applied by <c>AddRaskEvents</c>).</summary>
    public static void RegisterServices(Action<IServiceCollection, ServiceLifetime> registration) =>
        Registrations.Enqueue(registration);

    /// <summary>
    ///     Finds the fan-out invoker for an event type, or null when nothing handles it here.
    /// </summary>
    /// <param name="eventType">The event's concrete type.</param>
    /// <remarks>Public so the outbox, in its own package, runs the in-memory handlers of an event it delivers.</remarks>
    public static EventInvoker? FindEventInvoker(Type eventType)
    {
        ArgumentNullException.ThrowIfNull(eventType);
        return EventTable.Current.FindEventInvoker(eventType);
    }

    internal static EventInvoker? GetEventInvoker(Type eventType) => EventTable.Current.FindEventInvoker(eventType);

    internal static void ApplyRegistrations(IServiceCollection services, ServiceLifetime lifetime)
    {
        foreach (var registration in Registrations)
        {
            registration(services, lifetime);
        }
    }
}
