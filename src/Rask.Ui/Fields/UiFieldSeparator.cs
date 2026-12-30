namespace Rask;

/// <summary>shadcn's <c>FieldSeparator</c>: a line between groups, with a word on it or none.</summary>
public sealed partial class UiFieldSeparator : Component
{
    /// <summary>Classes for the line's box.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Class(UiLook.FieldSeparator, Class).Data(("slot", "field-separator"), ("content", Children is null ? "false" : "true"))[
            Ui.Separator.Class(UiLook.FieldSeparatorSeparator),
            Children is null ? null : Span.Class(UiLook.FieldSeparatorContent).Data("slot", "field-separator-content")[Children]
        ];
}
