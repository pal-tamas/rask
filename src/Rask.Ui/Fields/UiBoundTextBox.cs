namespace Rask;

/// <summary>What the kit's bound textareas share.</summary>
/// <typeparam name="T">The member's type.</typeparam>
public abstract partial class UiBoundTextBox<T> : UiBoundTyped<T>
{
    private protected abstract HTMLTextAreaElement<T> Shown(HTMLTextAreaElement<T> area);

    /// <inheritdoc cref="UiTextBox.Rows" />
    public int? Rows { get; set; }

    /// <inheritdoc cref="UiTextBox.Wrap" />
    public string? Wrap { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var area = Bind is { } bind ? Textarea.Bind(bind).Validate(Validate).AfterBind(AfterBind).Live(Live).Blur(Blur).Debounce(Debounce).Defer(Defer) : Textarea.Value(Value).OnChange(OnChange);
        area = area.Id(ControlId).Placeholder(Placeholder).Rows(Rows).Wrap(Wrap).Disabled(Disabled == true).Aria("describedby", FieldScope.For(ControlId)?.DescribedBy);
        return Shown(Said(Typed.On(area, this)));
    }
}
