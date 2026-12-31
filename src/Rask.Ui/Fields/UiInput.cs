namespace Rask;

/// <summary>shadcn's <c>Input</c>. <c>Ui.Input.Bind(() =&gt; order.Name)</c> two-way binds it; inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</summary>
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
        Ui.Input.Bind(bind).Id(Id).Class(Class).Placeholder(Placeholder).Disabled(Disabled).ReadOnly(ReadOnly).Autofocus(Autofocus).MaxLength(MaxLength).Pattern(Pattern).Autocomplete(Autocomplete).Type(Type).Live(Live).Blur(Blur);
}
