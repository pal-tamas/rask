namespace Rask;

/// <summary>shadcn's <c>DropdownMenuContent</c>: the menu. The arrows, letters and Escape are the runtime's.</summary>
public sealed partial class UiDropdownMenuContent : Component
{
    /// <summary>Which edge of the trigger it lines up with; the start when unset.</summary>
    public Ui.Align? Align { get; set; }

    /// <summary>Classes for the menu.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var align = Align switch { Ui.Align.End => "end", Ui.Align.Center => "center", _ => "start" };
        return Div.Id(PopupScope.Here?.Id).Popover(Rask.Core.Popover.Auto).Role("menu").TabIndex(-1)
            .Class("ui-popup", UiLook.DropdownMenuContent, Class).Style(PopupScope.Here?.Hangs(align))
            .Data(("slot", "dropdown-menu-content"), ("open", ""), ("side", "bottom"), ("rask-place", $"bottom {align} 4 0"),
                ("rask-menu-pointer", ""), ("rask-menu-cursor", ""), ("rask-lock", ""))[Children ?? []];
    }
}
