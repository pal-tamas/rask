namespace Rask;

/// <summary>shadcn's <c>ScrollArea</c>: a box whose content scrolls inside it, whichever way it runs over, with thin bars.</summary>
/// <remarks>The bars are the browser's own, so the wheel, touch and the keyboard are too. Give it a size with a class: <c>h-72 w-48</c>.</remarks>
public sealed partial class UiScrollArea : UiBlock
{
    private static HTMLDivElement Viewport(HTMLDivElement viewport) => viewport.TabIndex(0);
}
