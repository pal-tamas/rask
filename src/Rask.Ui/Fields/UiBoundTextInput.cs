namespace Rask;

/// <summary>What the kit's bound inputs share.</summary>
/// <typeparam name="T">The member's type.</typeparam>
public abstract partial class UiBoundTextInput<T> : UiBound<T>
{
    private protected virtual string Slot => "input";

    private protected virtual string Drawn => UiLook.Input;

    /// <inheritdoc cref="UiTextInput.Placeholder" />
    public string? Placeholder { get; set; }

    /// <inheritdoc cref="UiTextInput.ReadOnly" />
    public bool? ReadOnly { get; set; }

    /// <inheritdoc cref="UiTextInput.Autofocus" />
    public bool? Autofocus { get; set; }

    /// <inheritdoc cref="UiTextInput.MaxLength" />
    public int? MaxLength { get; set; }

    /// <inheritdoc cref="UiTextInput.Pattern" />
    public string? Pattern { get; set; }

    /// <inheritdoc cref="UiTextInput.Autocomplete" />
    public string? Autocomplete { get; set; }

    /// <inheritdoc cref="UiTextInput.Type" />
    public InputType? Type { get; set; }

    /// <inheritdoc cref="UiTextInput.Live" />
    public bool? Live { get; set; }

    /// <inheritdoc cref="UiTextInput.Blur" />
    public bool? Blur { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var input = Bind is { } bind ? Input.Bind(bind).Validate(Validate).AfterBind(AfterBind).Live(Live).Blur(Blur) : Input.Value(Value).OnChange(OnChange);
        var marks = Type is null && Bind is { } typed ? NumberMarks.For(typeof(T), RaskValidation.ShapeOf(ExpressionAccessor.Parse(typed))) : null;
        if (marks is not null)
        {
            input = NumberMarks.On(input, marks);
        }

        return input.Id(ControlId).Class(Drawn, Class).Data(Pairs.Of(("slot", Slot), Pairs.When(marks is not null, "rask-mask-money", marks?.Attribute))).Type(marks is null ? Type : InputType.Text).Placeholder(Placeholder ?? DisplayNames.PromptOf(Bind)).Autofocus(Autofocus == true)
            .MaxLength(MaxLength).Pattern(Pattern).Autocomplete(Autocomplete).Disabled(Disabled == true).ReadOnly(ReadOnly == true).Aria("describedby", FieldScope.For(ControlId)?.DescribedBy);
    }
}
