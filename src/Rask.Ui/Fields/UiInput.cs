namespace Rask;

/// <summary>shadcn's <c>Input</c>. <c>Ui.Input.Bind(() =&gt; order.Name)</c> two-way binds it; inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</summary>
public sealed partial class UiInput : UiPlain
{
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

    /// <summary>What the browser may fill it with.</summary>
    public string? Autocomplete { get; set; }

    /// <summary>What it is for: an e-mail address, a password, a file.</summary>
    public InputType? Type { get; set; }

    /// <summary>In a bound field: writes the member as the reader types.</summary>
    public bool? Live { get; set; }

    /// <summary>In a bound field: writes the member as the reader leaves it.</summary>
    public bool? Blur { get; set; }

    private protected override Component Over<T>(Expression<Func<T>> bind) => Ui.Input.Bind(bind).Id(Id).Class(Class).Placeholder(Placeholder).Disabled(Disabled).ReadOnly(ReadOnly)
        .Autofocus(Autofocus).MaxLength(MaxLength).Autocomplete(Autocomplete).Type(Type).Live(Live).Blur(Blur);

    /// <inheritdoc />
    protected override Component? Render() =>
        Input.Of<string>().Id(Id).Class(UiLook.Input, Class).Data(Pairs.With(Data, ("slot", "input"))).Aria(Aria).Type(Type).Placeholder(Placeholder).Autocomplete(Autocomplete)
            .MaxLength(MaxLength).Disabled(Disabled == true).ReadOnly(ReadOnly == true).Autofocus(Autofocus == true).Attributes(Pairs.Of(Pairs.When(Required == true, "required", null)));
}
