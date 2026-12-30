namespace Rask;

/// <summary>shadcn's <c>RadioGroup</c>: one of a few, all in sight. Inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</summary>
/// <remarks>
///     <para><b>Invalid</b></para>
///     <para>In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. <c>Ui.Field.Data(("invalid", "true"))</c> and <c>.Aria(("invalid", "true"))</c> say it by hand.</para>
/// </remarks>
public sealed partial class UiRadioGroup : UiPlain
{
    private string? _own;

    private protected override Component Over<T>(Expression<Func<T>> bind)
    {
        UiBoundRadioGroup<T> over = Ui.RadioGroup.Bind(bind).Id(Id).Class(Class).Disabled(Disabled);
        return Children is null ? over : over[Children];
    }

    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Id(Id).Role("radiogroup").Class(UiLook.RadioGroup, Class).Data(Pairs.With(Data, ("slot", "radio-group"))).Aria(Aria)[
            Context.Provide(new RadioScope(Name ?? Id ?? (_own ??= "ui-radio-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture)), null, Disabled == true, false, null))[Children ?? []]
        ];
}
