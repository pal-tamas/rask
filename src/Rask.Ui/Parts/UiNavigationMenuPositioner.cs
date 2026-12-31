namespace Rask;

public sealed partial class UiNavigationMenuPositioner : UiBlock
{
    private static bool IsDrawn => NavigationMenuScope.Here?.Panel is not null;

    private static Component? InViewport() => NavigationMenuScope.Here?.Panel;

    private static HTMLDivElement Positioner(HTMLDivElement box, Ui.Side side, Ui.Align align, int sideOffset, int alignOffset)
    {
        var place = PopupScope.Here;
        return box.Id(place?.Id).Popover(Rask.Core.Popover.Auto).Style(place?.Hangs(side, align, sideOffset, alignOffset))
            .Data(Pairs.Of(("side", PopupScope.Name(side)), ("align", PopupScope.Name(align)), ("rask-place", PopupScope.Told(side, align, sideOffset, alignOffset)), ("rask-navigation-panel", "")));
    }
}
