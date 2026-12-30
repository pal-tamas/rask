namespace Rask;

/// <summary>shadcn's <c>Switch</c>: plain, or, inside <c>Ui.Field.Bind(…)</c>, over the field's member.</summary>
/// <remarks>
///     <para><b>Disabled</b></para>
///     <para><c>.Disabled()</c> on the control is enough: the field around it is drawn so too, as it is for a member this reader may not change.</para>
///     <para><b>Invalid</b></para>
///     <para>In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. <c>Ui.Field.Data(("invalid", "true"))</c> and <c>.Aria(("invalid", "true"))</c> say it by hand.</para>
/// </remarks>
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
