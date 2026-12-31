namespace Rask;

/// <summary>What the kit's inputs share.</summary>
public abstract partial class UiTextInput : UiTyped
{
    private protected abstract HTMLInputElement<string> Shown(HTMLInputElement<string> input);

    /// <summary>The regular expression the browser holds what is typed against, before it submits.</summary>
    public string? Pattern { get; set; }

    /// <summary>What it is for: an e-mail address, a password, a file.</summary>
    public InputType? Type { get; set; }

    /// <summary>The least the browser takes, of a number or a day.</summary>
    public string? Min { get; set; }

    /// <summary>The most the browser takes, of a number or a day.</summary>
    public string? Max { get; set; }

    /// <summary>How far apart the numbers it takes stand: <c>"0.01"</c>.</summary>
    public string? Step { get; set; }

    /// <summary>The id of the <c>&lt;datalist&gt;</c> whose words it offers.</summary>
    public string? List { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Shown(Typed.On(Input.Of<string>().Id(Id).Name(Name).Data(Data ?? Pairs.None).Aria(Aria).Type(Type).Placeholder(Placeholder).Pattern(Pattern).Min(Min).Max(Max).Step(Step).List(List)
            .Disabled(Disabled == true).Attributes(Pairs.With(Attributes, Pairs.When(Required == true, "required", null))), this));
}
