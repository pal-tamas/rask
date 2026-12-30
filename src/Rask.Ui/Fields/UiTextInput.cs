namespace Rask;

/// <summary>What the kit's inputs share.</summary>
public abstract partial class UiTextInput : UiPlain
{
    private protected virtual string Slot => "input";

    private protected virtual string Drawn => UiLook.Input;

    /// <summary>Shown while it is empty.</summary>
    public string? Placeholder { get; set; }

    /// <summary>Whether it is shown and can't be changed.</summary>
    public bool? ReadOnly { get; set; }

    /// <summary>Whether the browser asks for it before it submits.</summary>
    public bool? Required { get; set; }

    /// <summary>Whether it takes the focus as it arrives.</summary>
    public bool? Autofocus { get; set; }

    /// <summary>The most characters it takes.</summary>
    public int? MaxLength { get; set; }

    /// <summary>The regular expression the browser holds what is typed against, before it submits.</summary>
    public string? Pattern { get; set; }

    /// <summary>What the browser may fill it with.</summary>
    public string? Autocomplete { get; set; }

    /// <summary>What it is for: an e-mail address, a password, a file.</summary>
    public InputType? Type { get; set; }

    /// <summary>In a bound field: writes the member as the reader types.</summary>
    public bool? Live { get; set; }

    /// <summary>In a bound field: writes the member as the reader leaves it.</summary>
    public bool? Blur { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Input.Of<string>().Id(Id).Name(Name).Class(Drawn, Class).Data(Pairs.With(Data, ("slot", Slot))).Aria(Aria).Type(Type).Placeholder(Placeholder).Autocomplete(Autocomplete)
            .MaxLength(MaxLength).Pattern(Pattern).Disabled(Disabled == true).ReadOnly(ReadOnly == true).Autofocus(Autofocus == true).Attributes(Pairs.Of(Pairs.When(Required == true, "required", null)));
}
