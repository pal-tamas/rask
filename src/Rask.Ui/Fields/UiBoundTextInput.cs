namespace Rask;

/// <summary>What the kit's bound inputs share.</summary>
/// <typeparam name="T">The member's type.</typeparam>
public abstract partial class UiBoundTextInput<T> : UiBoundTyped<T>
{
    private protected abstract HTMLInputElement<T> Shown(HTMLInputElement<T> input);

    /// <inheritdoc cref="UiTextInput.Pattern" />
    public string? Pattern { get; set; }

    /// <inheritdoc cref="UiTextInput.Type" />
    public InputType? Type { get; set; }

    /// <inheritdoc cref="UiTextInput.Min" />
    public string? Min { get; set; }

    /// <inheritdoc cref="UiTextInput.Max" />
    public string? Max { get; set; }

    /// <inheritdoc cref="UiTextInput.Step" />
    public string? Step { get; set; }

    /// <inheritdoc cref="UiTextInput.List" />
    public string? List { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var input = Bind is { } bind ? Input.Bind(bind).Validate(Validate).AfterBind(AfterBind).Live(Live).Blur(Blur).Debounce(Debounce).Defer(Defer) : Input.Value(Value).OnChange(OnChange);
        var marks = Type is null && Bind is { } typed ? NumberMarks.For(typeof(T), RaskValidation.ShapeOf(ExpressionAccessor.Parse(typed))) : null;
        if (marks is not null)
        {
            input = NumberMarks.On(input, marks);
        }

        input = input.Id(ControlId).Data(Pairs.Of(Pairs.When(marks is not null, "rask-mask-money", marks?.Attribute))).Type(marks is null ? Type : InputType.Text).Placeholder(Placeholder ?? DisplayNames.PromptOf(Bind))
            .Pattern(Pattern).Min(Min).Max(Max).Step(Step).List(List).Disabled(Disabled == true).Aria("describedby", FieldScope.For(ControlId)?.DescribedBy);
        return Shown(Said(Typed.On(input, this)));
    }
}
