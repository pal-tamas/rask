namespace Rask;

/// <summary>shadcn's <c>Input</c> over a member.</summary>
/// <typeparam name="T">The member's type: the text is read as one, and shown as one.</typeparam>
[RaskChainEntry("UiInput")]
public sealed partial class UiBoundInput<T> : UiBound<T>
{
    /// <inheritdoc cref="UiInput.Placeholder" />
    public string? Placeholder { get; set; }

    /// <inheritdoc cref="UiInput.ReadOnly" />
    public bool? ReadOnly { get; set; }

    /// <inheritdoc cref="UiInput.Autofocus" />
    public bool? Autofocus { get; set; }

    /// <inheritdoc cref="UiInput.MaxLength" />
    public int? MaxLength { get; set; }

    /// <inheritdoc cref="UiInput.Autocomplete" />
    public string? Autocomplete { get; set; }

    /// <inheritdoc cref="UiInput.Type" />
    public InputType? Type { get; set; }

    /// <inheritdoc cref="UiInput.Live" />
    public bool? Live { get; set; }

    /// <inheritdoc cref="UiInput.Blur" />
    public bool? Blur { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var input = Bind is { } bind ? Input.Bind(bind).Validate(Validate).AfterBind(AfterBind).Live(Live).Blur(Blur) : Input.Value(Value).OnChange(OnChange);
        return input.Id(ControlId).Class(UiLook.Input, Class).Data("slot", "input").Type(Type).Placeholder(Placeholder ?? DisplayNames.PromptOf(Bind)).Autofocus(Autofocus == true)
            .MaxLength(MaxLength).Autocomplete(Autocomplete).Disabled(Disabled == true).ReadOnly(ReadOnly == true).Aria("describedby", FieldScope.For(ControlId)?.DescribedBy);
    }
}
