namespace Rask;

/// <summary>The menu beside the row.</summary>
public abstract partial class UiMenuSubContent : UiBlock
{
    private protected static Component Portal(Component popup) => popup;

    private protected static HTMLDivElement Popup(HTMLDivElement popup) =>
        popup.TabIndex(-1).Class("ui-menu-flyout").Style("position-anchor:--" + MenuSubScope.Here?.Anchor).Data(("open", ""), ("side", "right"), ("rask-menu-pointer", ""));
}
