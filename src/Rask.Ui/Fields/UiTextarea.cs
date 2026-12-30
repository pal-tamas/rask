namespace Rask;

/// <summary>shadcn's <c>Textarea</c>, bound or plain as <see cref="UiInput" /> is.</summary>
public sealed partial class UiTextarea : UiPlain
{
    /// <summary>Shown while it is empty.</summary>
    public string? Placeholder { get; set; }

    /// <summary>How many lines it shows.</summary>
    public int? Rows { get; set; }

    /// <summary>Whether it is shown and can't be changed.</summary>
    public bool? ReadOnly { get; set; }

    /// <summary>Whether it takes the focus as it arrives.</summary>
    public bool? Autofocus { get; set; }

    /// <summary>The most characters it takes.</summary>
    public int? MaxLength { get; set; }

    /// <summary>In a bound field: writes the member as the reader types.</summary>
    public bool? Live { get; set; }

    /// <summary>In a bound field: writes the member as the reader leaves it.</summary>
    public bool? Blur { get; set; }

    private protected override Component Over<T>(Expression<Func<T>> bind) => Ui.Textarea.Bind(bind).Id(Id).Class(Class).Placeholder(Placeholder).Rows(Rows).Disabled(Disabled)
        .ReadOnly(ReadOnly).Autofocus(Autofocus).MaxLength(MaxLength).Live(Live).Blur(Blur);

    /// <inheritdoc />
    protected override Component? Render() =>
        Textarea.Of<string>().Id(Id).Class(UiLook.Textarea, Class).Data(Pairs.With(Data, ("slot", "textarea"))).Aria(Aria).Placeholder(Placeholder).Rows(Rows)
            .MaxLength(MaxLength).Disabled(Disabled == true).ReadOnly(ReadOnly == true);
}
