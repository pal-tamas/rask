namespace Rask;

/// <summary>Base UI's <c>ContextMenu.Trigger</c>: a right click in it, or the keyboard's menu key, opens the menu.</summary>
internal static class ContextMenuPrimitive
{
    internal static HTMLDivElement Trigger(HTMLDivElement area) => area.Data("rask-contextmenu", PopupScope.Here?.Id);
}
