using Rask.Core.DragAndDrop;

namespace Rask.Core.Components;

// Headless drag-and-drop: renders no DOM of its own, takes a Body delegate, and hands it a
// DragDropContext describing the in-flight drag. The consumer draws its own draggable items and
// drop zones, wiring the context's DragStart/DragOver/Drop/DragEnd delegates onto them and
// reading IsDropTarget/SourceZone/... to style feedback. When an item is dropped, DragDrop fires
// OnDrop with a DragDropMove({FromZone,FromIndex} -> {ToZone,ToIndex}); the consumer
// owns the backing collections and performs the actual move.
//
// Zones are arbitrary string keys: a single-list reorder uses one zone, a Kanban board uses one
// per column. See /drag-drop in the showcase for both patterns.
//
// Invoked through the generated factory `Components.DragDrop(...)`; the render delegate is the
// `Body` parameter (named so to avoid colliding with Component.Render(), same as VirtualizeModel).

/// <summary>
///     Moves something on the page with the mouse: a row to another place, a card to another column. You draw the items and move them in your
///     own list; this knows what is dragged and over what.
/// </summary>
/// <remarks>
///     <para>
///         A zone is a name of yours: one for a list, one for each column of a board. Give each item the four handlers of <c>ctx</c> with its
///         zone and its index. <c>ctx.IsDropTarget</c> and <c>ctx.IsSource</c> say how to draw it meanwhile. <c>OnDrop</c> gets the move, and
///         <c>move.ApplyTo(list)</c> makes it; <c>move.ApplyTo(from, to)</c> between two lists.
///     </para>
///     <code source="DragDropSortableDemo.cs">https://rask.sh/docs/guides/drag-and-drop/</code>
///     <code source="DragDropKanbanDemo.cs">https://rask.sh/docs/guides/drag-and-drop/</code>
///     <para><b>The common mistake</b></para>
///     <para>
///         Leaving it the only way. A keyboard cannot drag, and on a phone it is hard: give the row a button that moves it, too.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Fruits : Component
/// {
///     private readonly List<string> _fruits = ["Apple", "Banana", "Cherry"];
///
///     protected override Component? Render() =>
///         DragDrop
///             .Body(ctx => Ul[_fruits.Select((fruit, i) => Li.Key(fruit).Draggable()
///                 .OnDragStart(ctx.DragStart("fruits", i))
///                 .OnDragOver(ctx.DragOver("fruits", i))
///                 .OnDrop(ctx.Drop("fruits", i))
///                 .OnDragEnd(ctx.DragEnd)[fruit])])
///             .OnDrop(move => move.ApplyTo(_fruits));
/// }
///     ]]></code>
/// </example>
/// <page address="drag-and-drop" description="Reorder a list or move cards between the columns of a board by drag and drop, in C# alone: zones, drop targets, and one call that makes the move." title="Drag and drop" steps="none" group="Frontend" order="11" search="Drag and drop in C# without JavaScript" />
public sealed class DragDrop : Component
{
    // The render fragment. Called with a fresh DragDropContext every render; returns the user's
    // chosen root Component for the drag region. Named "Body" (not "Render") to avoid colliding
    // with Component.Render().

    /// <summary>
    ///     Your markup for the drop region, given the current drag state so it can show a hover style.
    /// </summary>
    public new Fn<DragDropContext, Component>? Body { get; set; }

    // Fired once when an item is dropped onto a zone, in whichever shape the consumer wrote — the
    // carrier holds a sync or an async handler under the one name.

    /// <summary>Called with what was dropped once the drop completes.</summary>
    public Callback<DragDropMove> OnDrop { get; set; }

    // DragDrop reads mutable internal drag state (source / hover target) that the framework can't
    // observe through props, so every render must re-execute — same reasoning as VirtualizeModel.
    protected override bool BypassRenderCache => true;

    internal string? SourceZoneInternal { get; private set; }

    internal int SourceIndexInternal { get; private set; } = -1;

    internal string? TargetZoneInternal { get; private set; }

    internal int TargetIndexInternal { get; private set; } = -1;

    internal void BeginDrag(string zone, int index)
    {
        SourceZoneInternal = zone;
        SourceIndexInternal = index;
        TargetZoneInternal = null;
        TargetIndexInternal = -1;
    }

    internal void HoverTarget(string zone, int index)
    {
        // Ignore hover updates when no drag is active (a stray dragover after a drop).
        if (SourceZoneInternal is null)
        {
            return;
        }

        TargetZoneInternal = zone;
        TargetIndexInternal = index;
    }

    internal void EndDrag()
    {
        SourceZoneInternal = null;
        SourceIndexInternal = -1;
        TargetZoneInternal = null;
        TargetIndexInternal = -1;
    }

    // Routes a drop to the consumer's handler in whatever shape they wrote it. `Invoke` hands back a
    // completed ValueTask for a synchronous handler — it has already run — and `AsTask()` turns that into
    // the cached completed task, so the sync path never acquires a Task it did not need.
    internal Task CommitDropAsync(string zone, int index)
    {
        if (TryTakeMove(zone, index) is not { } move)
        {
            return Task.CompletedTask;
        }

        return OnDrop.Invoke(move).AsTask();
    }

    // Snapshots the source, clears all drag state, and returns the move — or null if no drag was
    // active (a drop fired without a matching dragstart). Clearing before invoking the callback
    // keeps the state consistent if the handler triggers a synchronous re-render.
    private DragDropMove? TryTakeMove(string zone, int index)
    {
        var sourceZone = SourceZoneInternal;
        var sourceIndex = SourceIndexInternal;
        EndDrag();
        return sourceZone is null ? null : new DragDropMove(sourceZone, sourceIndex, zone, index);
    }

    protected override Component? Render()
    {
        if (Body is not { } body)
        {
            throw new InvalidOperationException(
                "DragDrop has no Body, so there is nothing for it to render. Body is a delegate "
                + "receiving the drag context: DragDrop.Body(ctx => Div[ … ]).");
        }

        return body.Invoke(new DragDropContext(this))!;
    }
}
