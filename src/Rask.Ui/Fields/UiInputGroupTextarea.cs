namespace Rask;

/// <summary>shadcn's <c>InputGroupTextarea</c>: the textarea of a group, which draws the frame for it. It binds as <see cref="UiTextarea" /> does.</summary>
public sealed partial class UiInputGroupTextarea : UiTextBox
{
    private protected override HTMLTextAreaElement<string> Shown(HTMLTextAreaElement<string> area) => Drawn(area, Class);

    private protected override Component Over<T>(Expression<Func<T>> bind) =>
        Ui.InputGroupTextarea.Bind(bind).Id(Id).Class(Class).Data(Data).Aria(Aria).Attributes(Attributes).Disabled(Disabled)
            .Placeholder(Placeholder).ReadOnly(ReadOnly).Autofocus(Autofocus).MinLength(MinLength).MaxLength(MaxLength).Autocomplete(Autocomplete)
            .Autocapitalize(Autocapitalize).Autocorrect(Autocorrect).Spellcheck(Spellcheck).InputMode(InputMode).EnterKeyHint(EnterKeyHint).Live(Live).Blur(Blur)
            .Debounce(Debounce).Defer(Defer).Ref(Ref).OnKeyDown(OnKeyDown).OnFocus(OnFocus).OnBlur(OnBlur).Rows(Rows).Wrap(Wrap);
}
