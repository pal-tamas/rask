namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>ScrollArea</c>: a box whose content scrolls inside it, whichever way it runs over, with thin bars.</para>
///     <para><b>Usage</b></para>
///     <para>The bars are the browser's own, so the wheel, touch and the keyboard are too. Give it a size with a class: <c>h-72 w-48</c>.</para>
/// </remarks>
public sealed partial class UiScrollArea : UiBlock
{
    private static HTMLDivElement Viewport(HTMLDivElement viewport) => viewport.TabIndex(0);
}
