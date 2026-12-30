namespace Rask;

/// <summary>shadcn's <c>HoverCardContent</c>: the card.</summary>
public sealed partial class UiHoverCardContent : UiBlock
{
    /// <summary>The side of the trigger it opens on; below when unset.</summary>
    public Ui.Side? Side { get; set; }

    /// <summary>Which edge of the trigger it lines up with; centred when unset.</summary>
    public Ui.Align? Align { get; set; }

    /// <summary>How many pixels it keeps from the trigger; 4 when unset.</summary>
    public int? SideOffset { get; set; }

    /// <summary>How many pixels it is moved along the trigger; 4 when unset.</summary>
    public int? AlignOffset { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (side, align, gap, shift) = (Side ?? Ui.Side.Bottom, Align ?? Ui.Align.Center, SideOffset ?? 4, AlignOffset ?? 4);
        var place = PopupScope.Here;
        Id ??= place?.Id;
        return PopupScope.Aside(Box("hover-card-content", "ui-popup " + UiLook.HoverCardContent, ("open", ""), ("side", PopupScope.Name(side)), ("rask-place", PopupScope.Told(side, align, gap, shift)))
            .Popover(Rask.Core.Popover.Auto).Style(place?.Hangs(side, align, gap, shift) + (Style is null ? "" : ";" + Style))[Children ?? []]);
    }
}
