namespace Rask;

/// <summary>Base UI's <c>Popover.Popup</c>: the browser opens and shuts it, and the page where it keeps whether it is open.</summary>
internal static class PopoverPrimitive
{
    internal static Component Portal(Component popup) => PopupScope.Aside(popup);

    internal static HTMLDivElement Popup(HTMLDivElement popup, Ui.Side side, Ui.Align align, int sideOffset, int alignOffset)
    {
        var place = PopupScope.Here;
        popup = popup.Id(place?.Id).Popover(Rask.Core.Popover.Auto).TabIndex(-1).Class("ui-popup").Style(place?.Hangs(side, align, sideOffset, alignOffset))
            .Data(Pairs.Of(("open", ""), ("side", PopupScope.Name(side)), ("rask-place", PopupScope.Told(side, align, sideOffset, alignOffset)),
                Pairs.When(place?.Open is not null, "rask-popover-open", place?.Open == true ? "true" : "false")));
        return place?.Toggled is { } toggled ? popup.OnToggle(e => toggled(e.NewState is "open")) : popup;
    }
}
