namespace Rask;

/// <summary>shadcn's <c>Textarea</c>, bound or plain as <see cref="UiInput" /> is.</summary>
public sealed partial class UiTextarea : UiTextBox
{
    private protected override HTMLTextAreaElement<string> Shown(HTMLTextAreaElement<string> area) => Drawn(area, Class);

    private protected override Component Over<T>(Expression<Func<T>> bind) =>
        Ui.Textarea.Bind(bind).Id(Id).Class(Class).Placeholder(Placeholder).Rows(Rows).Disabled(Disabled).ReadOnly(ReadOnly).Autofocus(Autofocus).MaxLength(MaxLength).Live(Live).Blur(Blur);
}
