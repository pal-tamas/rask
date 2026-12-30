namespace Rask;

/// <summary>shadcn's <c>Textarea</c> over a member.</summary>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiTextarea")]
public sealed partial class UiBoundTextarea<T> : UiBound<T>
{
    /// <inheritdoc cref="UiInput.Placeholder" />
    public string? Placeholder { get; set; }

    /// <inheritdoc cref="UiTextarea.Rows" />
    public int? Rows { get; set; }

    /// <inheritdoc cref="UiInput.ReadOnly" />
    public bool? ReadOnly { get; set; }

    /// <inheritdoc cref="UiInput.MaxLength" />
    public int? MaxLength { get; set; }

    /// <inheritdoc cref="UiInput.Autofocus" />
    public bool? Autofocus { get; set; }

    /// <inheritdoc cref="UiInput.Live" />
    public bool? Live { get; set; }

    /// <inheritdoc cref="UiInput.Blur" />
    public bool? Blur { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var area = Bind is { } bind ? Textarea.Bind(bind).Validate(Validate).AfterBind(AfterBind).Live(Live).Blur(Blur) : Textarea.Value(Value).OnChange(OnChange);
        return area.Id(ControlId).Class(UiLook.Textarea, Class).Data("slot", "textarea").Placeholder(Placeholder).Rows(Rows)
            .MaxLength(MaxLength).Disabled(Disabled == true).ReadOnly(ReadOnly == true).Aria("describedby", FieldScope.For(ControlId)?.DescribedBy);
    }
}
