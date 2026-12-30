namespace Rask;

/// <summary>What the kit's bound textareas share.</summary>
/// <typeparam name="T">The member's type.</typeparam>
public abstract partial class UiBoundTextBox<T> : UiBound<T>
{
    private protected virtual string Slot => "textarea";

    private protected virtual string Drawn => UiLook.Textarea;

    /// <inheritdoc cref="UiTextInput.Placeholder" />
    public string? Placeholder { get; set; }

    /// <inheritdoc cref="UiTextBox.Rows" />
    public int? Rows { get; set; }

    /// <inheritdoc cref="UiTextInput.ReadOnly" />
    public bool? ReadOnly { get; set; }

    /// <inheritdoc cref="UiTextInput.MaxLength" />
    public int? MaxLength { get; set; }

    /// <inheritdoc cref="UiTextInput.Autofocus" />
    public bool? Autofocus { get; set; }

    /// <inheritdoc cref="UiTextInput.Live" />
    public bool? Live { get; set; }

    /// <inheritdoc cref="UiTextInput.Blur" />
    public bool? Blur { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var area = Bind is { } bind ? Textarea.Bind(bind).Validate(Validate).AfterBind(AfterBind).Live(Live).Blur(Blur) : Textarea.Value(Value).OnChange(OnChange);
        return area.Id(ControlId).Class(Drawn, Class).Data("slot", Slot).Placeholder(Placeholder).Rows(Rows)
            .MaxLength(MaxLength).Disabled(Disabled == true).ReadOnly(ReadOnly == true).Aria("describedby", FieldScope.For(ControlId)?.DescribedBy);
    }
}
