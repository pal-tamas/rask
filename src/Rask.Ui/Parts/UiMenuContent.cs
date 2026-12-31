namespace Rask;

/// <summary>The menu, whatever opens it. The arrows, letters and Escape are the runtime's.</summary>
public abstract partial class UiMenuContent : UiBlock
{
    /// <summary>Whether the page behind it stands still while it is open.</summary>
    private protected virtual bool Locks => true;

    /// <summary>What it is laid out by: it hangs from its trigger.</summary>
    private protected virtual string? Hangs(Ui.Side side, Ui.Align align, int gap, int shift) => PopupScope.Here?.Hangs(side, align, gap, shift);

    private protected static Component Portal(Component popup) => PopupScope.Aside(popup);

    // It takes the focus as it opens, so the arrows, the letters and Tab are the menu's however it was opened.
    private protected HTMLDivElement Popup(HTMLDivElement popup, Ui.Side side, Ui.Align align, int sideOffset, int alignOffset) =>
        popup.Id(PopupScope.Here?.Id).Popover(Rask.Core.Popover.Auto).TabIndex(-1).Autofocus(true).Class("ui-popup").Style(Hangs(side, align, sideOffset, alignOffset))
            .Data(Pairs.Of(("open", ""), ("side", PopupScope.Name(side)), ("rask-place", PopupScope.Told(side, align, sideOffset, alignOffset)),
                ("rask-menu-pointer", ""), ("rask-menu-cursor", ""), Pairs.When(Locks, "rask-lock", "")));
}
