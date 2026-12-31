namespace Rask.Core.Components;

/// <summary>The numbers of one kind that a chart draws.</summary>
public abstract partial class ChartSeries : ChartMarked
{
    /// <summary>What it is called, where the member's own name doesn't say it.</summary>
    public string? Name { get; set; }

    /// <summary>The series of one name stand on each other.</summary>
    public string? StackId { get; set; }

    /// <summary>The colour of each row, where a row has its own: <c>.Fill((Visit v) =&gt; v.Fill)</c>.</summary>
    public ChartKey? FillKey { get; set; }

    internal abstract ChartSeriesItem Item(ChartReader inside);

    private protected ChartSeriesItem Item(ChartMark mark, ChartReader inside) => new(mark)
    {
        Key = DataKey ?? ChartKey.Row,
        Name = Name,
        Stack = StackId,
        Fill = Fill,
        FillKey = FillKey,
        Cells = inside.Cells,
        Stroke = Stroke,
        Class = Class,
        Svg = Svg,
        Labels = inside.Labels,
    };
}
