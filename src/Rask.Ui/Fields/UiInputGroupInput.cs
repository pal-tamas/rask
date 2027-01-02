namespace Rask;

/// <summary>shadcn's <c>InputGroupInput</c>: the input of a group, which draws the frame for it. It binds as <see cref="UiInput" /> does.</summary>
/// <remarks>
///     <para><b>Custom Input</b></para>
///     <para>An input of your own takes the group's frame and its focus when it says <c>.Data("slot", "input-group-control")</c>.</para>
/// </remarks>
public sealed partial class UiInputGroupInput : UiTextInput
{
    private protected override HTMLInputElement<string> Shown(HTMLInputElement<string> input) => Drawn(input, Class);

    private protected override Component Over<T>(Expression<Func<T>> bind) =>
        Ui.InputGroupInput.Bind(bind).Id(Id).Class(Class).Data(Data).Aria(Aria).Attributes(Attributes).Disabled(Disabled)
            .Placeholder(Placeholder).ReadOnly(ReadOnly).Autofocus(Autofocus).MinLength(MinLength).MaxLength(MaxLength).Autocomplete(Autocomplete)
            .Autocapitalize(Autocapitalize).Autocorrect(Autocorrect).Spellcheck(Spellcheck).InputMode(InputMode).EnterKeyHint(EnterKeyHint).Live(Live).Blur(Blur)
            .Debounce(Debounce).Defer(Defer).Ref(Ref).OnKeyDown(OnKeyDown).OnFocus(OnFocus).OnBlur(OnBlur).Pattern(Pattern).Type(Type).Min(Min).Max(Max)
            .Step(Step).List(List);
}
