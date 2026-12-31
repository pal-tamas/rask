using System.Runtime.InteropServices;

namespace Rask.Core;

/// <summary>
///     PROTOTYPE — the runtime the generated builder setters call into (see
///     <c>RaskBuilderSetters*.g.cs</c>).
/// </summary>
/// <remarks>
///     Public because the setters are emitted into the GLOBAL namespace of every consuming assembly —
///     an extension method is only found when its namespace is in scope, and the global namespace
///     encloses all — so they cannot reach an internal member of Rask.Core. The generator also fills a
///     second half of this class in (<c>RaskBuilderReset.g.cs</c>): the reset routines for the shared
///     <see cref="Element" />/<see cref="Component" /> surface, which is why it is <c>partial</c>.
/// </remarks>
public static partial class BuilderRuntime
{
    /// <summary>
    ///     Records a prop change on <paramref name="target" /> when the setter's value differs from the
    ///     one already there, so the deferred commit reports <c>propsChanged: true</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This is the setter-chain half of what the generated factory does in one shot: snapshot
    ///         every folding prop, assign them all, then <c>NotifyParameters(__c, __propsChanged)</c>.
    ///         A chain has no natural end, so the "did anything change" fold is accumulated here as it
    ///         happens and the notification is deferred to the end of the parent's <c>Render()</c>.
    ///     </para>
    ///     <para>
    ///         <see cref="EqualityComparer{T}" /> matches the factory exactly: reference equality for a
    ///         reference type that does not override <c>Equals</c>, structural for primitives. The
    ///         factory's exclusions are honoured by the generator instead of here — <c>Key</c> (a
    ///         reconciliation identity, not a reactive prop), auto-wrapped callbacks and raw delegates
    ///         (a fresh closure every render, so folding them would force a change every frame) and
    ///         delegate props simply get a setter with no <c>Track</c> call.
    ///     </para>
    ///     <para>
    ///         The value it compares against is the one the PREVIOUS render left on the component, not a
    ///         freshly defaulted one: a folding prop is reset at the end of the render (see
    ///         <see cref="Pending" />), never before the chain runs, precisely so this comparison keeps
    ///         the factory's meaning.
    ///     </para>
    /// </remarks>
    public static void Track<TValue>(Component target, TValue oldValue, TValue newValue)
    {
        if (!EqualityComparer<TValue>.Default.Equals(oldValue, newValue))
        {
            target.MarkEntryPropsChangedInternal();
        }
    }

    /// <summary>Marks <paramref name="target" /> as prop-changed unconditionally.</summary>
    /// <remarks>
    ///     The generated reset routines have already compared the prop to its default before calling
    ///     this, so re-running <see cref="Track{TValue}" />'s comparison would be pure waste.
    /// </remarks>
    public static void MarkChanged(Component target) => target.MarkEntryPropsChangedInternal();

    /// <summary>Records that a chain assigned a callback prop on <paramref name="target" />.</summary>
    /// <remarks>
    ///     Paired with <see cref="HasCallbacks" />, and emitted by every non-folding callback setter so
    ///     the eager reset knows whether this component has a callback to put back at all.
    /// </remarks>
    public static void MarkCallbacks(Component target) => target.MarkCallbackAssignedInternal();

    /// <summary>
    ///     Whether <paramref name="target" /> has a callback to put back. Guards the eager reset's
    ///     callback block: <c>false</c> means every one of them already holds its default and the whole
    ///     walk is dead work.
    /// </summary>
    /// <remarks>
    ///     A peek. One reset pass runs several of these routines — a component's own eager reset calls
    ///     the shared <c>Element</c> one first — so they must all see the same answer; the entry clears
    ///     the record once, after the reset it drove has finished.
    /// </remarks>
    public static bool HasCallbacks(Component target) => target.HasCallbackAssignedInternal();

    /// <summary>Clears the callback record, once the eager reset that read it has run.</summary>
    public static void ClearCallbacks(Component target) => target.ClearCallbackAssignedInternal();

    // Stamps the tag a [Tag] entry builds. Every call, not just the first: positional reuse is keyed by
    // TYPE, so an `em` from the last render can come back as this render's `strong`.
    internal static T Tag<T>(T element, ushort tagId)
        where T : Element
    {
        element.TagId = tagId;
        return element;
    }

    /// <summary>
    ///     The bit a folding prop of the shared <see cref="Element" />/<see cref="Component" /> surface
    ///     may claim. Own (per-component) props are numbered from here up.
    /// </summary>
    /// <remarks>
    ///     Fixed rather than "however many the shared surface currently has" so a component compiled
    ///     against one version of Rask.Core cannot have its own bits collide with a shared prop added in
    ///     a later one. The generator falls back to an eager reset for any prop that does not fit.
    ///     <para>
    ///         Raised 16 -> 32 when the global attributes landed (#693): the shared surface reached 19
    ///         folding props and RASK041 fired. Moving it is a REBUILD-REQUIRED change — a component
    ///         compiled against the old value numbered its own props from 16, which the shared surface now
    ///         occupies — so the value here and the generator's copy must move together, and everything
    ///         must be rebuilt against the pair. That is the whole reason RASK041 exists rather than the
    ///         overflow being silent.
    ///     </para>
    /// </remarks>
    public const int OwnPendingBit = 32;

    // ---- Pending resets --------------------------------------------------------------------------
    //
    // A generated FACTORY assigns EVERY parameter each render, so a prop the caller omitted this render
    // is put back to its default and cannot survive from the last one. A setter chain only writes the
    // props it names, and the entry hands back the same instance — so without this, `Div.Id("x")` on one
    // render and `Div` on the next still renders `id="x"`.
    //
    // The reset cannot simply run when the entry is created: `Track` above compares the incoming value
    // to the one already on the component, and defaulting it first would make every constant prop look
    // like a change on every frame (defeating the render cache for anything built by an entry). So the
    // entry instead marks its folding props PENDING, each setter clears its own bit as it writes, and
    // whatever is still pending when the parent's Render() returns is reset then — with the previous
    // value still in place, so the fold stays exactly what the factory would have reported.
    //
    // Non-folding props (delegates, Key) skip all of this: they are reset eagerly by the
    // entry, because they never participate in the fold and so cannot disturb it.

    // Create: builds another instance of Target's type, for the Key step that finds the entry handed it one
    // an unkeyed sibling holds (#1215) — see Component.ClaimKeyedChild.
    // Copy: replays the steps already written on Target onto the instance a Key step claims instead of it
    // (#1118) — see ClaimKey. Null for an element, which keeps positional identity and is never claimed.
    // Mutable for Written, which clears a pending bit where the slot sits.
    internal record struct EntrySlot(
        Component Parent,
        Component Target,
        Action<Component, ulong> Reset,
        ulong PendingMask,
        Action<Component, Component, ulong>? Copy,
        (Type Type, int Ordinal) ChildSlot,
        Func<IServiceProvider, Component> Create);

    // Thread-static rather than a field on the component or its LiveState: LiveState is allocated per
    // node on a mounted page, where one extra reference costs ~56 KB per 1,000 rows (see the note on
    // LiveState.Cached). The slots only have to survive from the entry to the end of the enclosing
    // Render(), which is a synchronous, strictly nested window, so a per-thread stack holds them for
    // free and is reused across renders — a tree built entirely from factories never touches it.
    [ThreadStatic]
    private static List<EntrySlot>? _slots;

    internal static void PushSlot(
        Component parent,
        Component target,
        Action<Component, ulong> reset,
        ulong pending,
        Action<Component, Component, ulong>? copy,
        (Type Type, int Ordinal) childSlot,
        Func<IServiceProvider, Component> create)
        => (_slots ??= new List<EntrySlot>()).Add(
            new EntrySlot(parent, target, reset, pending, copy, childSlot, create));

    // Scratch for the deferred commit's snapshot of a parent's child map (Component.CommitEach). Same
    // discipline and the same reasons as the slot stack above: per-thread so it costs no field on
    // LiveState, reused across renders so the steady state allocates nothing, and used as a stack —
    // each commit appends its own range and truncates back — so a lifecycle hook that re-enters another
    // component's render nests cleanly instead of clobbering the frame below it.
    [ThreadStatic]
    private static List<Component>? _commitBuffer;

    internal static List<Component> CommitBuffer => _commitBuffer ??= new List<Component>();

    /// <summary>Clears <paramref name="bit" /> — the prop it stands for was written by the chain.</summary>
    /// <remarks>
    ///     A backwards scan, not a lookup: a setter runs immediately after the entry that produced its
    ///     receiver, so the match is the top of the stack in every chain. It finds nothing at all when
    ///     the receiver came from a FACTORY (`Div().Class("x")`, valid during the migration) — that
    ///     component is fully re-assigned by its factory and must not be reset here.
    /// </remarks>
    public static void Written(Component target, ulong bit)
    {
        // In place, through the span (empty when no entry has run): storing the slot back through the
        // list's indexer copies all of it, four references and their write barriers, to change one mask.
        var slots = CollectionsMarshal.AsSpan(_slots);
        for (var i = slots.Length - 1; i >= 0; i--)
        {
            ref var slot = ref slots[i];
            if (ReferenceEquals(slot.Target, target))
            {
                slot.PendingMask &= ~bit;
                return;
            }
        }
    }

    // Takes off `target` now what no step has said of it so far, which else goes as the parent's render ends: what is there
    // afterwards was said in this chain, and a step that reads it (ComponentPropsSteps.With) does not read the last render's.
    internal static void ForgetUnsaid(Component target)
    {
        var slots = CollectionsMarshal.AsSpan(_slots);
        for (var i = slots.Length - 1; i >= 0; i--)
        {
            ref var slot = ref slots[i];
            if (!ReferenceEquals(slot.Target, target))
            {
                continue;
            }

            var pending = slot.PendingMask;
            var reset = slot.Reset;
            slot.PendingMask = 0;
            reset(target, pending);
            return;
        }
    }

    /// <summary>
    ///     Settles a keyed child's identity: hands back the instance this key owns, which may not be the
    ///     one the entry just built.
    /// </summary>
    /// <remarks>
    ///     The <c>Key</c> chain step routes through here so a keyed child is identified by its KEY rather
    ///     than by its position among its siblings (#685). The parent is found the same way
    ///     <see cref="Written" /> finds its slot — a backwards scan that matches on the top of the stack in
    ///     every chain, because the step runs immediately after the entry that pushed it.
    ///     <para>
    ///         When the key claims an earlier instance, the slot's target is repointed at it: the deferred
    ///         reset, the pending-bit bookkeeping and the lifecycle notification all run off that slot when
    ///         the parent's <c>Render()</c> returns, and every one of them must land on the component that
    ///         is actually being rendered here rather than on the one position happened to produce.
    ///     </para>
    /// </remarks>
    public static T ClaimKey<T>(T target, object? key) where T : Component
    {
        // A null key is the absence of one — Key(null) must not turn a positional child into a keyed one.
        if (key is null)
        {
            return target;
        }

        // ELEMENTS keep positional identity, deliberately. An element is fully re-specified by its chain
        // on every render — whatever the chain does not name, the deferred reset puts back — so which
        // instance it gets carries nothing, and its DOM identity comes from `data-rask-key` in the diff
        // codec rather than from here. A COMPONENT is the opposite: its private fields, its Mount
        // subscription and anything else it holds itself are exactly what position was losing (#685).
        //
        // Elements are where `Div.Class(…).Key(i)` is written in their hundreds, and none of them needs
        // claiming. Nor does a component keyed in the list of whoever it is handed to (a select's option, #1284):
        // it holds nothing, and its key is that list's to read.
        if (target is Element or IKeyedInItsList)
        {
            return Completed(target, key);
        }

        var slots = _slots;
        if (slots is null)
        {
            return target;
        }

        for (var i = slots.Count - 1; i >= 0; i--)
        {
            var slot = slots[i];
            if (!ReferenceEquals(slot.Target, target))
            {
                continue;
            }

            var chosen = slot.Parent.ClaimKeyedChild(target, key, slot.ChildSlot, slot.Create);
            if (!ReferenceEquals(chosen, target))
            {
                // The steps written BEFORE Key landed on the instance being discarded (#1118): replay them
                // onto the one the key kept. The still-pending bits are the props nothing named yet, so their
                // complement is what was written; the deferred reset then handles the rest on the kept
                // instance exactly as it would have on the provisional one.
                slot.Copy?.Invoke(target, chosen, ~slot.PendingMask);
                (target as ICarriesHandSteps)?.CarryTo(chosen);
                slots[i] = slot with { Target = chosen };
            }

            return Completed(chosen, key);
        }

        // No slot: the receiver came from a FACTORY rather than an entry (both surfaces compile side by
        // side), and the factory owns that component's identity itself. Leave it alone.
        return target;
    }

    // A Key written after the indexer completes the row it keys: its children are scoped by it now (#1309).
    private static T Completed<T>(T keyed, object key) where T : Component
    {
        if (keyed.Children is not null)
        {
            ScopeRow(keyed, key);
        }

        return keyed;
    }

    /// <summary>The prop bits still pending on <paramref name="target" />, for tests and diagnostics.</summary>
    internal static ulong Pending(Component target)
    {
        var slots = _slots;
        if (slots is not null)
        {
            for (var i = slots.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(slots[i].Target, target))
                {
                    return slots[i].PendingMask;
                }
            }
        }

        return 0UL;
    }

    // Runs the reset for every entry `parent` built during the Render() that just returned.
    //
    // In practice a parent's slots are a contiguous run at the top of the stack — a child's own Render()
    // happens later, during serialization, by which time this has already popped — so this normally
    // stops at the first slot from the end. It keeps scanning anyway rather than treating that as an
    // invariant: a Render() that re-enters another component's render (a nested ToHtml(), say) could
    // bury one of this parent's slots under someone else's, and a slot left behind is both a stale prop
    // that never gets reset and a leak on a stack that is only ever popped by its owner. The scan runs
    // only while entries are in flight — a tree built entirely from factories never allocates the list
    // and returns on the null check above.
    internal static void DrainSlots(Component parent)
    {
        var slots = _slots;
        if (slots is null)
        {
            return;
        }

        // Reset what this parent owns (in creation order, the order the chains ran), settle the class watches of
        // all of it in one pass, then compact everything else down. No allocation, and no reliance on where the
        // slots sit.
        var settle = false;
        var span = CollectionsMarshal.AsSpan(slots);
        foreach (ref var slot in span)
        {
            if (ReferenceEquals(slot.Parent, parent))
            {
                slot.Reset(slot.Target, slot.PendingMask);
                (slot.Target as ICarriesHandSteps)?.ChainEnded();
                settle |= MarkForSettling(slot.Target);
            }
        }

        if (settle)
        {
            SettleMarkedClasses();
        }

        var write = 0;
        for (var read = 0; read < slots.Count; read++)
        {
            var slot = slots[read];
            if (ReferenceEquals(slot.Parent, parent))
            {
                ClearClassMarks(slot.Target);
                continue;
            }

            slots[write++] = slot;
        }

        slots.RemoveRange(write, slots.Count - write);
        if (slots.Count == 0)
        {
            DropOrphanedWatches();
        }
    }

    /// <summary>
    ///     How many entry slots are in flight on this thread. Paired with <see cref="DrainSlotsAbove" />
    ///     to bracket a chain built from OUTSIDE any component's <c>Render()</c>.
    /// </summary>
    internal static int SlotDepth => _slots?.Count ?? 0;

    /// <summary>
    ///     Drains every slot pushed above <paramref name="depth" /> — the resets that
    ///     <see cref="DrainSlots" /> would have run at the end of the enclosing <c>Render()</c>, for a
    ///     chain that had no enclosing <c>Render()</c> to end.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The slot stack is drained by the component that owns it, when its <c>Render()</c> returns.
    ///         A chain that runs during SERIALIZATION — the framework's own host injections, the live
    ///         runtime <c>&lt;script&gt;</c> and the host head contribution — is attributed to whichever
    ///         component is on the parent stack at that moment, and that component's <c>Render()</c>
    ///         returned long ago. Its drain has already run, so nothing ever pops the slot: it sits on a
    ///         <see cref="ThreadStaticAttribute" /> list holding a <c>Component</c> from a page that is
    ///         otherwise finished with, and through that component's <c>LiveState</c> the entire live
    ///         session — DI scope, component tree, buffers and all.
    ///     </para>
    ///     <para>
    ///         That is a leak with no upper bound and no symptom: the thread is a long-lived request
    ///         worker, so every page served on it retains one whole session for the life of the process.
    ///         Measured at ~1.1 MB per session on a 200-row page, growing linearly
    ///         (<c>session-churn</c>, whose whole purpose is to report exactly this and which had been
    ///         crashing on startup, so nobody was reading it — #922).
    ///     </para>
    ///     <para>
    ///         Bracketing by DEPTH rather than by parent identity: a host contribution can itself render
    ///         nested components, and those push and drain their own slots in between, so the count
    ///         returns to where it was. Everything still above the mark is what this build left behind,
    ///         whoever it was attributed to.
    ///     </para>
    /// </remarks>
    internal static void DrainSlotsAbove(int depth)
    {
        var slots = _slots;
        if (slots is null || slots.Count <= depth)
        {
            return;
        }

        var settle = false;
        for (var i = depth; i < slots.Count; i++)
        {
            var slot = slots[i];
            slot.Reset(slot.Target, slot.PendingMask);
            (slot.Target as ICarriesHandSteps)?.ChainEnded();
            settle |= MarkForSettling(slot.Target);
        }

        if (settle)
        {
            SettleMarkedClasses();
        }

        for (var i = depth; i < slots.Count; i++)
        {
            ClearClassMarks(slots[i].Target);
        }

        slots.RemoveRange(depth, slots.Count - depth);
        if (slots.Count == 0)
        {
            DropOrphanedWatches();
        }
    }

    // ---- Entry construction ----------------------------------------------------------------------
    //
    // The bodies live here rather than on Component because the generator emits ONE canonical entry per
    // component into a public `RaskEntries{Assembly}` class in the global namespace (see
    // `RaskBuilderEntryHost.g.cs`), and every per-component forwarder — this assembly's and every
    // consumer's — routes through it. A static class cannot reach Component's `protected static`
    // helpers, so the reachable half has to be public and non-derived. Component's `Entry`/`EntryDi`/
    // `EntryBound` are thin forwarders onto these and stay the documented, protected surface.

    /// <inheritdoc cref="Component.Entry{T}" />
    public static T Entry<T>(
        Action<Component> reset,
        Action<Component, ulong> pendingReset,
        ulong pending,
        bool hasLifecycle = true,
        Action<Component, Component, ulong>? copy = null)
        where T : Component, new()
    {
        if (Live.LiveRenderContext.Walking is not { } ctx)
        {
            return new T();
        }

        var component = ctx.GetOrCreateEntry<T>(static _ => new T(), pendingReset, pending, hasLifecycle, copy);
        reset(component);
        ClearCallbacks(component);
        return component;
    }

    /// <inheritdoc cref="Component.EntryDi{T}" />
    public static T EntryDi<[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(
        System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors)] T>(
        Action<Component> reset,
        Action<Component, ulong> pendingReset,
        ulong pending,
        bool hasLifecycle = true,
        Action<Component, Component, ulong>? copy = null)
        where T : Component
    {
        if (Live.LiveRenderContext.Walking is { } ctx)
        {
            var component = ctx.GetOrCreateEntry<T>(
                static sp => Microsoft.Extensions.DependencyInjection.ActivatorUtilities.CreateInstance<T>(sp),
                pendingReset,
                pending,
                hasLifecycle,
                copy);
            reset(component);
            ClearCallbacks(component);
            return component;
        }

        // Built after a hook's await: the walk it came from is over, but its services still answer — a fresh
        // instance, filed nowhere, as an off-walk entry of any other component is.
        if (Live.LiveRenderContext.Current?.Services is { } services)
        {
            return Microsoft.Extensions.DependencyInjection.ActivatorUtilities.CreateInstance<T>(services);
        }

        throw new InvalidOperationException(
            $"Component '{typeof(T)}' takes services in its constructor, so only a running Rask app can create it. "
            + "Render it from a page the app serves (in a test, through Rendered.Visit or Rendered.Render), or give it a "
            + "parameterless constructor.");
    }

    /// <inheritdoc cref="Component.EntryRequired{T}" />
    public static T EntryRequired<[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(
        System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] T>(
        Action<Component> reset,
        Action<Component, ulong> pendingReset,
        ulong pending,
        bool hasLifecycle = true,
        Action<Component, Component, ulong>? copy = null)
        where T : Component
    {
        if (Live.LiveRenderContext.Walking is not { } ctx)
        {
            return Activator.CreateInstance<T>();
        }

        var component = ctx.GetOrCreateEntry<T>(
            static _ => Activator.CreateInstance<T>(), pendingReset, pending, hasLifecycle, copy);
        reset(component);
        ClearCallbacks(component);
        return component;
    }
}
