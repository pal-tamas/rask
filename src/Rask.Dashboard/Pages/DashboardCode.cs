namespace Rask.Dashboard.Pages;

/// <summary>Text that is code — a payload, a stack trace — kept as written, in a box that scrolls rather than stretching the page.</summary>
internal sealed partial class DashboardCode : Component
{
    private const string Look = "max-h-80 overflow-auto rounded-lg border bg-muted/50 p-3 font-mono text-xs whitespace-pre-wrap wrap-anywhere";

    /// <summary>The text, as it is.</summary>
    public required string Content { get; set; }

    /// <summary>A heading over the box.</summary>
    public string? Label { get; set; }

    /// <summary>An error: the box and its text are drawn red.</summary>
    public bool? Danger { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Class("grid gap-2")[
            Label is null ? null : H3.Class("text-sm font-medium")[Label],
            Pre.Class(Look, Danger is true ? "border-destructive/30 text-destructive" : null)[Content]
        ];
}
