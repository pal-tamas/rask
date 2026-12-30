namespace Rask;

/// <summary>shadcn's <c>ToggleGroupItem</c>: one toggle of the group.</summary>
public sealed partial class UiToggleGroupItem : UiBlock
{
    /// <summary>What the group's member holds while it is pressed; the words written inside when unset.</summary>
    public object? Value { get; set; }

    /// <summary>Whether it can't be pressed.</summary>
    public bool? Disabled { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    /// <inheritdoc />
    protected override Component? Render()
    {
        var group = ToggleGroupScope.Here ?? throw new InvalidOperationException("Ui.ToggleGroupItem stands in a Ui.ToggleGroup, which says which of them is pressed.");
        var value = Value ?? UiPickItem.WordsIn(Children).Trim();
        var pressed = group.Pressed.Contains(value) ? "true" : "false";
        var off = Disabled == true || group.Disabled;
        UiDrawing.Space(Children);
        var button = Button.Type(Rask.Core.ButtonType.Button).Id(Id).Style(Style).Class(UiLook.ToggleGroupItem, ToggleLook.Of(group.Variant, group.Size), Class).Disabled(off)
            .Aria(Pairs.With(Aria, ("pressed", pressed)))
            .Data(Pairs.With(Data, ("slot", "toggle-group-item"), ("variant", ToggleLook.Name(group.Variant)), ("size", ToggleLook.Name(group.Size)),
                ("spacing", group.Spacing.ToString(CultureInfo.InvariantCulture)), ("rask-pressed", pressed), ("rask-bar-item", "")));
        return (off ? button : button.OnClick(() => group.Press(value)))[Children ?? []];
    }
}
