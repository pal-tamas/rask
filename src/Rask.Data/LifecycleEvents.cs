using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Rask.Cqrs;

namespace Rask.Data;

/// <summary>
///     Every aggregate's generated lifecycle events — <c>XCreated</c>, <c>XUpdated</c>, <c>XDeleted</c> — and how to make
///     each, registered by generated code; and which of them anything hears, so a save raises only those.
/// </summary>
/// <remarks>Public only so generated code can register; an application does not call it.</remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class LifecycleEvents
{
    private static readonly ConcurrentDictionary<Type, Lifecycle> ByAggregate = new();

    // The events made before the store gave the aggregate its key, and how to make them again once it has.
    private static readonly ConditionalWeakTable<IEvent, Late> LateIds = new();

    // What the last look found: (registry version, registrations) → whether anything is wanted at all.
    private static (int Registry, int Registered, bool Any) _any = (-1, -1, false);

    /// <summary>Registers <paramref name="aggregate" />'s three lifecycle events. Called by generated code.</summary>
    /// <param name="aggregate">The aggregate type.</param>
    /// <param name="created">Its <c>XCreated</c>.</param>
    /// <param name="create">Makes the <c>XCreated</c> of the aggregate handed in.</param>
    /// <param name="updated">Its <c>XUpdated</c>.</param>
    /// <param name="update">Makes the <c>XUpdated</c> of the aggregate handed in, from what changed and what it held.</param>
    /// <param name="deleted">Its <c>XDeleted</c>.</param>
    /// <param name="delete">Makes the <c>XDeleted</c> of the aggregate handed in, from its read face as it was.</param>
    /// <remarks>An event the app took the name of (RASK202) is passed as null, with its maker.</remarks>
    public static void Register(
        Type aggregate,
        Type? created,
        Func<object, IEvent>? create,
        Type? updated,
        Func<object, IReadOnlyList<string>, IReadOnlyDictionary<string, object?>, IEvent>? update,
        Type? deleted,
        Func<object, object?, IEvent>? delete)
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        ByAggregate[aggregate] = new Lifecycle(created, create, updated, update, deleted, delete);
    }

    /// <summary>The aggregate whose lifecycle event <paramref name="eventType" /> is, or null for any other event.</summary>
    /// <param name="eventType">An event type.</param>
    public static Type? AggregateOf(Type eventType)
    {
        ArgumentNullException.ThrowIfNull(eventType);
        return ByAggregate.FirstOrDefault(pair => pair.Value.Created == eventType || pair.Value.Updated == eventType || pair.Value.Deleted == eventType).Key;
    }

    /// <summary>The lifecycle of <paramref name="aggregate" />, or null when none is generated for it.</summary>
    internal static Lifecycle? Of(Type aggregate) => ByAggregate.TryGetValue(aggregate, out var lifecycle) ? lifecycle : null;

    /// <summary>
    ///     Whether any lifecycle event is heard anywhere — a handler, a page's component, a test's fake — so a save that would raise
    ///     none pays this read and nothing more.
    /// </summary>
    internal static bool AnyWanted
    {
        get
        {
            if (ByAggregate.IsEmpty)
            {
                return false;
            }

            if (Events.Recording)
            {
                return true;
            }

            var seen = _any;
            var registry = CqrsRegistry.Version;
            if (seen.Registry == registry && seen.Registered == ByAggregate.Count)
            {
                return seen.Any;
            }

            var any = ByAggregate.Values.Any(static l => Handled(l.Created) || Handled(l.Updated) || Handled(l.Deleted));
            _any = (registry, ByAggregate.Count, any);
            return any;
        }
    }

    /// <summary>Whether <paramref name="lifecycleEvent" /> is heard: handled, or recorded by a test's fake.</summary>
    internal static bool Wanted(Type? lifecycleEvent) =>
        lifecycleEvent is not null && (Events.Recording || CqrsRegistry.IsHandled(lifecycleEvent));

    private static bool Handled(Type? lifecycleEvent) => lifecycleEvent is not null && CqrsRegistry.IsHandled(lifecycleEvent);

    /// <summary>Records that <paramref name="e" /> was made before the store keyed <paramref name="aggregate" />.</summary>
    internal static void MadeBeforeKey(IEvent e, object aggregate, Func<object, IEvent> remake) =>
        LateIds.AddOrUpdate(e, new Late(aggregate, remake));

    /// <summary>Whether <paramref name="e" /> waits for its aggregate's key.</summary>
    internal static bool IsBeforeKey(IEvent e) => LateIds.TryGetValue(e, out var late) && late.Made is null;

    /// <summary>Makes again, with the key the store gave, the event made before it.</summary>
    internal static void Key(IEvent e)
    {
        if (LateIds.TryGetValue(e, out var late) && late.Made is null)
        {
            late.Made = late.Remake(late.Owner);
        }
    }

    /// <summary>
    ///     <paramref name="e" />, or the event made again for it once its aggregate was keyed — what a publish and the
    ///     outbox hand on.
    /// </summary>
    /// <param name="e">An event a save raised.</param>
    /// <returns>The event to hand on.</returns>
    public static IEvent Keyed(IEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return LateIds.TryGetValue(e, out var late) && late.Made is { } keyed ? keyed : e;
    }

    /// <summary>One aggregate's three lifecycle events.</summary>
    internal sealed record Lifecycle(
        Type? Created,
        Func<object, IEvent>? Create,
        Type? Updated,
        Func<object, IReadOnlyList<string>, IReadOnlyDictionary<string, object?>, IEvent>? Update,
        Type? Deleted,
        Func<object, object?, IEvent>? Delete)
    {
        /// <summary>Whether <paramref name="e" /> is one of these.</summary>
        internal bool Owns(IEvent e)
        {
            var type = e.GetType();
            return type == Created || type == Updated || type == Deleted;
        }
    }

    private sealed class Late(object aggregate, Func<object, IEvent> remake)
    {
        public object Owner { get; } = aggregate;

        public Func<object, IEvent> Remake { get; } = remake;

        public IEvent? Made { get; set; }
    }
}
