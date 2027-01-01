namespace Rask.Dashboard.Pages;

/// <summary>One line of <see cref="DashboardFacts" />: its name, and its value in Flux's strong text.</summary>
internal sealed partial class DashboardFact : Component
{
    public required string Label { get; set; }

    public string? Value { get; set; }

    /// <summary>The value is code — an id, a timestamp, a pragma — and is drawn in the monospace face.</summary>
    public bool? Mono { get; set; }

    /// <summary>Something is wrong: painted red.</summary>
    public bool? Danger { get; set; }

    /// <summary>Worth a look: painted amber.</summary>
    public bool? Warning { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
    [
        Dt.Class("text-muted-foreground")[Label],
        Dd.Class("font-medium", Mono is true ? "font-mono break-all" : "break-words", DashboardParts.Ink(Danger, Warning))[Value]
    ];
}
