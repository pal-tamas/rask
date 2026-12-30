namespace Rask;

/// <summary>shadcn's <c>TooltipContent</c>: the words.</summary>
public sealed partial class UiTooltipContent : UiBlock
{
    /// <summary>The side of the trigger it opens on; above when unset.</summary>
    public Ui.Side? Side { get; set; }

    /// <summary>Which edge of the trigger it lines up with; centred when unset.</summary>
    public Ui.Align? Align { get; set; }

    /// <summary>How many pixels it keeps from the trigger; 4 when unset.</summary>
    public int? SideOffset { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (side, align, gap) = (Side ?? Ui.Side.Top, Align ?? Ui.Align.Center, SideOffset ?? 4);
        var place = TooltipScope.Here?.Place;
        Id ??= place?.Id;
        return PopupScope.Aside(Box("tooltip-content", "ui-popup " + UiLook.TooltipContent, ("open", ""), ("side", PopupScope.Name(side)), ("align", PopupScope.Name(align)), ("rask-place", PopupScope.Told(side, align, gap)))
            .Popover(Rask.Core.Popover.Manual).Role("tooltip").Style(place?.Hangs(side, align, gap) + (Style is null ? "" : ";" + Style))[
            Children ?? [],
            Div.Class("ui-tooltip-point", UiLook.TooltipArrow).Data("side", PopupScope.Name(side)).Aria("hidden", "true")
        ]);
    }
}
