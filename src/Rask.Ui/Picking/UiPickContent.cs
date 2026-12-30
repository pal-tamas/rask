namespace Rask;

/// <summary>What the popups of a combobox and of a select share: where they open.</summary>
public abstract partial class UiPickContent : Component
{
    /// <summary>The side it opens on; below when unset.</summary>
    public Ui.Side? Side { get; set; }

    /// <summary>Which edge it lines up with; the start when unset.</summary>
    public Ui.Align? Align { get; set; }

    /// <summary>How many pixels it keeps away.</summary>
    public int? SideOffset { get; set; }

    /// <summary>How many pixels it is moved along.</summary>
    public int? AlignOffset { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    private protected abstract string Part { get; }

    /// <summary>Which edge it lines up with when none is said.</summary>
    private protected virtual Ui.Align Lined => Ui.Align.Start;

    /// <summary>Whether its chosen row opens over the trigger.</summary>
    private protected virtual bool Over => false;

    // Opened and shut in the browser: the page says nothing of it, and hears nothing.
    private protected HTMLDivElement Popup(PickerScope scope, string slot, string look, int gap, params ReadOnlySpan<(string, string?)> marks)
    {
        var (side, align, away, along) = (Side ?? Ui.Side.Bottom, Align ?? Lined, SideOffset ?? gap, AlignOffset ?? 0);
        return Div.Id(scope.Picker.PanelId).Popover(Rask.Core.Popover.Auto).TabIndex(-1).Class("ui-popup ui-popup-list", look, Class)
            .Style(new PopupScope(scope.Picker.ListId).Hangs(side, align, away, along))
            .Data(Pairs.Of([("slot", slot), ("open", ""), ("side", PopupScope.Name(side)), ("rask-place", PopupScope.Told(side, align, away, along) + (Over ? " over" : "")), .. marks]));
    }
}
