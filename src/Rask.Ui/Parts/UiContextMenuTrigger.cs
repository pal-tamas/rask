namespace Rask;

/// <summary>shadcn's <c>ContextMenuTrigger</c>: the area the menu belongs to.</summary>
public sealed partial class UiContextMenuTrigger : UiBlock
{
    /// <inheritdoc />
    protected override Component? Render() => Box("context-menu-trigger", UiLook.ContextMenuTrigger, ("rask-contextmenu", PopupScope.Here?.Id))[Children ?? []];
}
