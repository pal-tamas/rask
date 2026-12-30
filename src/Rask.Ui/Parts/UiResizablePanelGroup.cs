namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>ResizablePanelGroup</c>: panels with a line between two that the reader moves, with the pointer or the arrow keys.</para>
///     <para><b>Usage</b></para>
///     <para>
///         A panel's <c>DefaultSize</c>, <c>MinSize</c> and <c>MaxSize</c> are hundredths of the group. Panels with no size share what is left. The group is
///         as high as what it stands in, so give one or the other a height. Its panels are written straight in it.
///     </para>
/// </remarks>
public sealed partial class UiResizablePanelGroup : UiBlock
{
    /// <summary>Whether its panels stand beside each other, or, <c>Vertical</c>, one under another.</summary>
    public Ui.ResizableOrientation? Orientation { get; set; }

    private bool IsVertical => Orientation == Ui.ResizableOrientation.Vertical;

    private HTMLDivElement Group(HTMLDivElement box) =>
        box.Style("overflow:hidden").Data("rask-resizable", IsVertical ? "vertical" : "horizontal").Aria("orientation", IsVertical ? "vertical" : "horizontal");

    private Component Scoped(Component drawn)
    {
        UiResizablePanel[] panels = [.. (Children ?? []).OfType<UiResizablePanel>()];
        var free = panels.Count(static p => p.DefaultSize is null);
        var left = 100 - panels.Sum(static p => p.DefaultSize ?? 0);
        return Context.Provide(new ResizableScope(IsVertical, free == 0 ? 1 : Math.Max(left, 0) / free))[drawn];
    }
}
