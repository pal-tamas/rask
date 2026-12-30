namespace Rask;

/// <summary>shadcn's <c>PopoverContent</c>.</summary>
public sealed partial class UiPopoverContent : Component
{
    /// <summary>Which edge of the trigger it lines up with; centred when unset.</summary>
    public Ui.Align? Align { get; set; }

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
        var align = Align switch { Ui.Align.Start => "start", Ui.Align.End => "end", _ => "center" };
        var panel = Div.Id(PopupScope.Here?.Id).Popover(Rask.Core.Popover.Auto).Role("dialog").Aria("label", AriaLabel).TabIndex(-1)
            .Class("ui-popup", UiLook.PopoverContent, Class).Style(PopupScope.Here?.Hangs(align))
            .Data(Pairs.Of(("slot", "popover-content"), ("open", ""), ("side", "bottom"), ("rask-place", $"bottom {align} 4 0"),
                Pairs.When(Shown is not null, "rask-popover-open", Shown == true ? "true" : "false")));

        return (Toggled is { } toggled ? panel.OnToggle(e => toggled(string.Equals(e.NewState, "open", StringComparison.Ordinal))) : panel)[Children ?? []];
    }

    internal UiPopoverContent Held(bool shown, Func<bool, Task> toggled)
    {
        (Shown, Toggled) = (shown, toggled);
        BuilderRuntime.MarkChanged(this);
        return this;
    }
}
