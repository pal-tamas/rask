namespace Rask;

/// <summary>shadcn's <c>SidebarInput</c>: a search in a sidebar. It binds as <see cref="UiInput" /> does.</summary>
public sealed partial class UiSidebarInput : UiTextInput
{
    private protected override HTMLInputElement<string> Shown(HTMLInputElement<string> input) => Drawn(input, Class);

    private protected override Component Over<T>(Expression<Func<T>> bind) =>
        Ui.SidebarInput.Bind(bind).Id(Id).Class(Class).Data(Data).Aria(Aria).Attributes(Attributes).Disabled(Disabled)
            .Placeholder(Placeholder).ReadOnly(ReadOnly).Autofocus(Autofocus).MinLength(MinLength).MaxLength(MaxLength).Autocomplete(Autocomplete)
            .Autocapitalize(Autocapitalize).Autocorrect(Autocorrect).Spellcheck(Spellcheck).InputMode(InputMode).EnterKeyHint(EnterKeyHint).Live(Live).Blur(Blur)
            .Debounce(Debounce).Defer(Defer).Ref(Ref).OnKeyDown(OnKeyDown).OnFocus(OnFocus).OnBlur(OnBlur).Pattern(Pattern).Type(Type).Min(Min).Max(Max)
            .Step(Step).List(List);
}
