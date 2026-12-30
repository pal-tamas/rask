namespace Rask.Shadcn;

/// <summary>shadcn's <c>Progress</c>: how much of something is done, from 0 to <see cref="Max" />.</summary>
/// <remarks>With no <see cref="Value" /> it says only that something is going on.</remarks>
public sealed partial class UiProgress : UiBlock
{
    private string? _own;

    /// <summary>How much is done.</summary>
    public double? Value { get; set; }

    /// <summary>What all of it is; 100 when unset.</summary>
    public double? Max { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var most = Max is > 0 and { } max ? max : 100;
        double? done = Value is { } value ? Math.Clamp(value, 0, most) : null;
        var scope = new ProgressScope(done / most, Id is null ? _own ??= "ui-progress-" + UiInstanceCounter.Next().ToString(CultureInfo.InvariantCulture) : Id + "-label");
        var width = done is null ? null : string.Create(CultureInfo.InvariantCulture, $"width:{done / most * 100:0.##}%");
        var labelled = (Children ?? []).Any(static c => c is UiProgressLabel);
        return Box("progress", Look.ProgressRoot, Pairs.When(done is null, "indeterminate", "")).Role("progressbar").Aria(Pairs.With(
            Aria, ("valuemin", "0"), ("valuemax", most.ToString(CultureInfo.InvariantCulture)), Pairs.When(done is not null, "valuenow", done?.ToString(CultureInfo.InvariantCulture)),
            Pairs.When(done is not null, "valuetext", scope.Words), Pairs.When(labelled, "labelledby", scope.LabelId)))[
            Context.Provide(scope)[Children ?? []],
            Ui.ProgressTrack[Ui.ProgressIndicator.Style(width)]
        ];
    }
}
