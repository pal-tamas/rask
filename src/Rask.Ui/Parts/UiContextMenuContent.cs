namespace Rask;

/// <summary>shadcn's <c>ContextMenuContent</c>: the menu at the pointer. It turns to the other side where there is no room.</summary>
public sealed partial class UiContextMenuContent : UiMenuContent
{
    // No trigger to hang from: the runtime says where the pointer was.
    private protected override string Hangs(Ui.Side side, Ui.Align align, int gap, int shift) =>
        "position:fixed;inset:auto;margin:0;left:var(--rask-context-x);top:var(--rask-context-y)";
}
