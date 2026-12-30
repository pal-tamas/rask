namespace Rask;

/// <summary>shadcn's <c>HoverCardContent</c>: what is shown beside the trigger.</summary>
public sealed partial class UiHoverCardContent : UiBlock
{
    private static Component Portal(Component popup) => PopupScope.Aside(popup);

    private static HTMLDivElement Popup(HTMLDivElement popup, Ui.Side side, Ui.Align align, int sideOffset, int alignOffset) =>
        popup.Id(PopupScope.Here?.Id).Popover(Rask.Core.Popover.Auto).Class("ui-popup").Style(PopupScope.Here?.Hangs(side, align, sideOffset, alignOffset))
            .Data(("open", ""), ("side", PopupScope.Name(side)), ("rask-place", PopupScope.Told(side, align, sideOffset, alignOffset)));
}
