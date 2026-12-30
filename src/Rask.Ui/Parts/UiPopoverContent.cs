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

    /// <summary>Set to close it from C#, after a day is picked.</summary>
    internal bool? Shown { get; set; }

    /// <summary>Runs as the browser opens and closes it.</summary>
    internal Func<bool, Task>? Toggled { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (side, align, gap, shift) = (Side ?? Ui.Side.Bottom, Align ?? Ui.Align.Center, SideOffset ?? 4, AlignOffset ?? 0);
        var panel = Div.Id(PopupScope.Here?.Id).Popover(Rask.Core.Popover.Auto).Role("dialog").Aria("label", AriaLabel).TabIndex(-1)
            .Class("ui-popup", UiLook.PopoverContent, Class).Style(PopupScope.Here?.Hangs(side, align, gap, shift))
            .Data(Pairs.Of(("slot", "popover-content"), ("open", ""), ("side", PopupScope.Name(side)), ("rask-place", PopupScope.Told(side, align, gap, shift)),
                Pairs.When(Shown is not null, "rask-popover-open", Shown == true ? "true" : "false")));

        return PopupScope.Aside((Toggled is { } toggled ? panel.OnToggle(e => toggled(e.NewState is "open")) : panel)[Children ?? []]);
    }

    internal UiPopoverContent Held(bool shown, Func<bool, Task> toggled)
    {
        (Shown, Toggled) = (shown, toggled);
        BuilderRuntime.MarkChanged(this);
        return this;
    }
}
