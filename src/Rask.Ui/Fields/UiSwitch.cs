namespace Rask;

/// <summary>shadcn's <c>Switch</c>: plain, or, inside <c>Ui.Field.Bind(…)</c>, over the field's member.</summary>
public sealed partial class UiSwitch : UiPlain
{
    /// <summary>On at first.</summary>
    public bool? Checked { get; set; }

    /// <summary>How large it is.</summary>
    public Ui.SwitchSize? Size { get; set; }

    private protected override bool Beside => true;

    private protected override Component Over<T>(Expression<Func<T>> bind) => Ui.Switch.Bind(bind).Id(Id).Class(Class).Disabled(Disabled);

    /// <inheritdoc />
    protected override Component? Render() =>
        Input.Of<bool>().Type(InputType.Checkbox).Role("switch").Id(Id).Name(Name).Class(UiLook.Switch, Class).Aria(Aria).Checked(Checked).Disabled(Disabled == true)
            .Data(Pairs.With(Data, ("slot", "switch"), ("size", Size == Ui.SwitchSize.Sm ? "sm" : "default")));
}
