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
    /// <summary>Hears the files the reader chose or dropped: <c>Ui.Input.OnFiles(files =&gt; Keep(files))</c>. It is then an input of type <c>file</c>.</summary>
    public Callback<IReadOnlyList<IRaskFile>> OnFiles { get; set; }

    /// <summary>Which files it takes: <c>".csv,.xml"</c>. The browser's word only: look at the file again on the server.</summary>
    public string? Accept { get; set; }

    /// <summary>Whether it takes more than one file.</summary>
    public bool? Multiple { get; set; }

    private protected override HTMLInputElement<string> Shown(HTMLInputElement<string> input) =>
        Drawn(OnFiles.HasValue ? input.Type(InputType.File).OnFiles(OnFiles).Accept(Accept).Multiple(Multiple == true) : input, Class);

    private protected override Component Over<T>(Expression<Func<T>> bind) =>
        Ui.Input.Bind(bind).Id(Id).Class(Class).Data(Data).Aria(Aria).Attributes(Attributes).Disabled(Disabled)
            .Placeholder(Placeholder).ReadOnly(ReadOnly).Autofocus(Autofocus).MinLength(MinLength).MaxLength(MaxLength).Autocomplete(Autocomplete)
            .Autocapitalize(Autocapitalize).Autocorrect(Autocorrect).Spellcheck(Spellcheck).InputMode(InputMode).EnterKeyHint(EnterKeyHint).Live(Live).Blur(Blur)
            .Debounce(Debounce).Defer(Defer).Ref(Ref).OnKeyDown(OnKeyDown).OnFocus(OnFocus).OnBlur(OnBlur).Pattern(Pattern).Type(Type).Min(Min).Max(Max)
            .Step(Step).List(List);
}
