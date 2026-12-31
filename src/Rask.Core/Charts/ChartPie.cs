namespace Rask.Core.Components;

/// <summary>A slice for each row, as large as its share: recharts' <c>Pie</c>.</summary>
public sealed partial class ChartPie : ChartSeries
{
    /// <summary>Its rows, where the chart has none of its own.</summary>
    public ChartRows? Data { get; set; }

    /// <summary>What names a row.</summary>
    public ChartKey? NameKey { get; set; }

    /// <summary>Where a slice begins, from the middle: pixels, or a share of the room, <c>40%</c>.</summary>
    public string? InnerRadius { get; set; }

    /// <summary>Where a slice ends. <c>80%</c> when unset.</summary>
    public string? OuterRadius { get; set; }

    /// <summary>The angle the first slice begins at, in degrees against the clock from the right.</summary>
    public double? StartAngle { get; set; }

    /// <summary>The angle the last slice ends at.</summary>
    public double? EndAngle { get; set; }

    /// <summary>How many degrees are free between two slices.</summary>
    public double? PaddingAngle { get; set; }

    /// <summary>What stands outside each slice: its number, or what the page draws there.</summary>
    public ChartDrawn<ChartLabelProps>? Label { get; set; }

    /// <summary>Whether a line leads from a slice to its label. It does when unset.</summary>
    public bool? LabelLine { get; set; }

    /// <summary>What is drawn in place of a slice, told where it stands.</summary>
    public ChartDrawn<ChartShapeProps>? Shape { get; set; }

    internal override ChartSeriesItem Item(ChartReader inside) => Item(ChartMark.Pie, inside) with
    {
        Fill = Fill ?? "#808080",
        NameKey = NameKey,
        Rows = Data?.All,
        Inner = InnerRadius,
        Outer = OuterRadius,
        From = StartAngle ?? 0,
        To = EndAngle ?? 360,
        Padding = PaddingAngle ?? 0,
        HasLabel = Label is not null,
        Label = Label?.Draw,
        HasLabelLine = LabelLine != false,
        Shape = Shape?.Draw,
    };
}
