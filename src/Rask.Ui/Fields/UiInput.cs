namespace Rask;

/// <summary>shadcn's <c>Input</c>. <c>Ui.Input.Bind(() =&gt; order.Name)</c> two-way binds it; inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</summary>
public sealed partial class UiInput : UiTextInput
{
    private protected override HTMLInputElement<string> Shown(HTMLInputElement<string> input) => Drawn(input, Class);

    private protected override Component Over<T>(Expression<Func<T>> bind) =>
        Ui.Input.Bind(bind).Id(Id).Class(Class).Placeholder(Placeholder).Disabled(Disabled).ReadOnly(ReadOnly).Autofocus(Autofocus).MaxLength(MaxLength).Pattern(Pattern).Autocomplete(Autocomplete).Type(Type).Live(Live).Blur(Blur);
}
