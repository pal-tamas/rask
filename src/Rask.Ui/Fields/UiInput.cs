namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Input</c>. <c>Ui.Input.Bind(() =&gt; order.Name)</c> two-way binds it; inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</para>
///     <para><b>Disabled</b></para>
///     <para><c>.Disabled()</c> on the control is enough: the field around it is drawn so too, as it is for a member this reader may not change.</para>
///     <para><b>Invalid</b></para>
///     <para>In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. <c>Ui.Field.Data(("invalid", "true"))</c> and <c>.Aria(("invalid", "true"))</c> say it by hand.</para>
/// </remarks>
public sealed partial class UiInput : UiTextInput
{
    private protected override HTMLInputElement<string> Shown(HTMLInputElement<string> input) => Drawn(input, Class);

    private protected override Component Over<T>(Expression<Func<T>> bind) =>
        Ui.Input.Bind(bind).Id(Id).Class(Class).Placeholder(Placeholder).Disabled(Disabled).ReadOnly(ReadOnly).Autofocus(Autofocus).MaxLength(MaxLength).Pattern(Pattern).Autocomplete(Autocomplete).Type(Type).Live(Live).Blur(Blur);
}
