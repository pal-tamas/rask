namespace Rask;

/// <summary>shadcn's <c>ChartLegendContent</c>: each series with its colour or its icon, and what the config calls it.</summary>
public sealed partial class UiChartLegendContent : UiBlock
{
    /// <summary>Which word of the config names a series: a member of the row, or the word itself.</summary>
    public ChartKey? NameKey { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private static ChartLegendProps? Told => Context.Get<ChartLegendProps>();

    private static bool IsDrawn => Told is { Payload.Count: > 0 };

    private static string VerticalAlign => Told?.VerticalAlign == Chart.VerticalAlign.Top ? "top" : "bottom";

    private IEnumerable<ChartLine> Payload => Told!.Payload.Select(said => ChartLine.Of(said, NameKey, said.DataKey, null));
}
