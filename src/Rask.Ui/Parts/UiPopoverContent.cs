namespace Rask;

/// <summary>shadcn's <c>PopoverContent</c>.</summary>
public sealed partial class UiPopoverContent : Component
{
    /// <summary>The side of the trigger it opens on; below when unset.</summary>
    public Ui.Side? Side { get; set; }

    /// <summary>Which edge of the trigger it lines up with; centred when unset.</summary>
    public Ui.Align? Align { get; set; }

    /// <summary>How many pixels it keeps from the trigger; 4 when unset.</summary>
    public int? SideOffset { get; set; }

    /// <summary>How many pixels it is moved along the trigger.</summary>
    public int? AlignOffset { get; set; }

    /// <summary>Classes for the panel.</summary>
    public string? Class { get; set; }

    /// <summary>Its name for assistive tech.</summary>
    public string? AriaLabel { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (side, align, gap, shift) = (Side ?? Ui.Side.Bottom, Align ?? Ui.Align.Center, SideOffset ?? 4, AlignOffset ?? 0);
        var place = PopupScope.Here;
        var panel = Div.Id(place?.Id).Popover(Rask.Core.Popover.Auto).Role("dialog").Aria("label", AriaLabel).TabIndex(-1)
            .Class("ui-popup", UiLook.PopoverContent, Class).Style(place?.Hangs(side, align, gap, shift))
            .Data(Pairs.Of(("slot", "popover-content"), ("open", ""), ("side", PopupScope.Name(side)), ("rask-place", PopupScope.Told(side, align, gap, shift)),
                Pairs.When(place?.Open is not null, "rask-popover-open", place?.Open == true ? "true" : "false")));

        return PopupScope.Aside((place?.Toggled is { } toggled ? panel.OnToggle(e => toggled(e.NewState is "open")) : panel)[Children ?? []]);
    }
}
