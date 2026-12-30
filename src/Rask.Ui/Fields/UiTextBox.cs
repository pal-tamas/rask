namespace Rask;

/// <summary>What the kit's textareas share.</summary>
public abstract partial class UiTextBox : UiPlain
{
    private protected virtual string Slot => "textarea";

    private protected virtual string Drawn => UiLook.Textarea;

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

    /// <inheritdoc />
    protected override Component? Render() =>
        Textarea.Of<string>().Id(Id).Name(Name).Class(Drawn, Class).Data(Pairs.With(Data, ("slot", Slot))).Aria(Aria).Placeholder(Placeholder).Rows(Rows)
            .MaxLength(MaxLength).Disabled(Disabled == true).ReadOnly(ReadOnly == true);
}
