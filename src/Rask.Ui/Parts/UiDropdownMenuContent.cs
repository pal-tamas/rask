namespace Rask;

/// <summary>shadcn's <c>DropdownMenuContent</c>: the menu. The arrows, letters and Escape are the runtime's.</summary>
public sealed partial class UiDropdownMenuContent : Component
{
    /// <summary>The side of the trigger it opens on; below when unset.</summary>
    public Ui.Side? Side { get; set; }

    /// <summary>Which edge of the trigger it lines up with; the start when unset.</summary>
    public Ui.Align? Align { get; set; }

    /// <summary>How many pixels it keeps from the trigger; 4 when unset.</summary>
    public int? SideOffset { get; set; }

    /// <summary>How many pixels it is moved along the trigger.</summary>
    public int? AlignOffset { get; set; }

    /// <summary>Classes for the menu.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (side, align, gap, shift) = (Side ?? Ui.Side.Bottom, Align ?? Ui.Align.Start, SideOffset ?? 4, AlignOffset ?? 0);
        return PopupScope.Aside(Div.Id(PopupScope.Here?.Id).Popover(Rask.Core.Popover.Auto).Role("menu").TabIndex(-1)
            .Class("ui-popup", UiLook.DropdownMenuContent, Class).Style(PopupScope.Here?.Hangs(side, align, gap, shift))
            .Data(("slot", "dropdown-menu-content"), ("open", ""), ("side", PopupScope.Name(side)), ("rask-place", PopupScope.Told(side, align, gap, shift)),
                ("rask-menu-pointer", ""), ("rask-menu-cursor", ""), ("rask-lock", ""))[Children ?? []]);
    }
}
