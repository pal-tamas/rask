namespace Rask;

/// <summary>shadcn's <c>Textarea</c>, bound or plain as <see cref="UiInput" /> is.</summary>
/// <remarks>
///     <para><b>Disabled</b></para>
///     <para><c>.Disabled()</c> on the control is enough: the field around it is drawn so too, as it is for a member this reader may not change.</para>
///     <para><b>Invalid</b></para>
///     <para>In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. <c>Ui.Field.Data(("invalid", "true"))</c> and <c>.Aria(("invalid", "true"))</c> say it by hand.</para>
/// </remarks>
public sealed partial class UiTextarea : UiTextBox
{
    private protected override HTMLTextAreaElement<string> Shown(HTMLTextAreaElement<string> area) => Drawn(area, Class);

    private protected override Component Over<T>(Expression<Func<T>> bind) =>
        Ui.Textarea.Bind(bind).Id(Id).Class(Class).Placeholder(Placeholder).Rows(Rows).Disabled(Disabled).ReadOnly(ReadOnly).Autofocus(Autofocus).MaxLength(MaxLength).Live(Live).Blur(Blur);
}
