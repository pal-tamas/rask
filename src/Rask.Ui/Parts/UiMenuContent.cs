namespace Rask;

/// <summary>What the menus share, whatever opens them. The arrows, letters and Escape are the runtime's.</summary>
public abstract partial class UiMenuContent : Component
{
    /// <summary>The side it opens on.</summary>
    public Ui.Side? Side { get; set; }

    /// <summary>Which edge of the trigger it lines up with.</summary>
    public Ui.Align? Align { get; set; }

    /// <summary>How many pixels it keeps from the trigger.</summary>
    public int? SideOffset { get; set; }

    /// <summary>How many pixels it is moved along the trigger.</summary>
    public int? AlignOffset { get; set; }

    /// <summary>Classes for the menu.</summary>
    public string? Class { get; set; }

    private protected abstract string PanelSlot { get; }

    private protected abstract string PanelLook { get; }

    /// <summary>Where it opens when nothing is said: shadcn's own numbers.</summary>
    private protected abstract (Ui.Side Side, Ui.Align Align, int Gap, int Shift) Lies { get; }

    /// <summary>Whether the page behind it stands still while it is open.</summary>
    private protected virtual bool Locks => true;

    /// <summary>What it is laid out by: it hangs from its trigger.</summary>
    private protected virtual string? Hangs(Ui.Side side, Ui.Align align, int gap, int shift) => PopupScope.Here?.Hangs(side, align, gap, shift);

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (side, align, gap, shift) = (Side ?? Lies.Side, Align ?? Lies.Align, SideOffset ?? Lies.Gap, AlignOffset ?? Lies.Shift);
        // It takes the focus as it opens, so the arrows, the letters and Tab are the menu's however it was opened.
        return PopupScope.Aside(Div.Id(PopupScope.Here?.Id).Popover(Rask.Core.Popover.Auto).Role("menu").TabIndex(-1).Autofocus(true)
            .Class("ui-popup", PanelLook, Class).Style(Hangs(side, align, gap, shift))
            .Data(Pairs.Of(("slot", PanelSlot), ("open", ""), ("side", PopupScope.Name(side)), ("rask-place", PopupScope.Told(side, align, gap, shift)),
                ("rask-menu-pointer", ""), ("rask-menu-cursor", ""), Pairs.When(Locks, "rask-lock", "")))[Children ?? []]);
    }
}
