namespace Rask;

/// <summary>What the kit's textareas share.</summary>
public abstract partial class UiTextBox : UiTyped
{
    private protected abstract HTMLTextAreaElement<string> Shown(HTMLTextAreaElement<string> area);

    /// <summary>How many lines it shows.</summary>
    public int? Rows { get; set; }

    /// <summary>How its lines are posted: <c>hard</c> for a line break where it wrapped.</summary>
    public string? Wrap { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Shown(Typed.On(Textarea.Of<string>().Id(Id).Name(Name).Data(Data ?? Pairs.None).Aria(Aria).Placeholder(Placeholder).Rows(Rows).Wrap(Wrap)
            .Disabled(Disabled == true).Attributes(Pairs.With(Attributes, Pairs.When(Required == true, "required", null))), this));
}
