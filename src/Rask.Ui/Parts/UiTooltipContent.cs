namespace Rask;

/// <summary>shadcn's <c>TooltipContent</c>: the words.</summary>
public sealed partial class UiTooltipContent : UiBlock
{
    private static Component Portal(Component popup) => PopupScope.Aside(popup);

    private static HTMLDivElement Popup(HTMLDivElement popup, Ui.Side side, Ui.Align align, int sideOffset, int alignOffset)
    {
        var place = TooltipScope.Here?.Place;
        return popup.Id(place?.Id).Popover(Rask.Core.Popover.Manual).Class("ui-popup").Style(place?.Hangs(side, align, sideOffset, alignOffset))
            .Data(("open", ""), ("side", PopupScope.Name(side)), ("align", PopupScope.Name(align)), ("rask-place", PopupScope.Told(side, align, sideOffset, alignOffset)));
    }

    private HTMLDivElement Arrow(HTMLDivElement arrow) => arrow.Class("ui-tooltip-point").Data("side", PopupScope.Name(Side ?? Ui.Side.Top)).Aria("hidden", "true");
}
