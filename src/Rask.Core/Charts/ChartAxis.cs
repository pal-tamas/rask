namespace Rask.Core.Components;

/// <summary>What an axis is, whichever way it goes.</summary>
public abstract partial class ChartAxis : ChartKeyed
{
    /// <summary>Whether it names the rows or measures them.</summary>
    public Chart.AxisType? Type { get; set; }

    /// <summary>Whether it is there only for its scale, and not drawn.</summary>
    public bool? Hide { get; set; }

    /// <summary>Whether its line is drawn. It is when unset.</summary>
    public bool? AxisLine { get; set; }

    /// <summary>Whether a short line stands at each name. It does when unset.</summary>
    public bool? TickLine { get; set; }

    /// <summary>How far the names stand from the axis, in pixels.</summary>
    public double? TickMargin { get; set; }

    /// <summary>How many numbers there are, about.</summary>
    public int? TickCount { get; set; }

    /// <summary>The least room between two names, in pixels: where there is less, one is left out.</summary>
    public double? MinTickGap { get; set; }

    /// <summary>What it says of a value.</summary>
    public ChartFormat? TickFormatter { get; set; }

    /// <summary>What is drawn in place of a name; <c>.Tick(false)</c> leaves them all out.</summary>
    public ChartDrawn<ChartTickProps>? Tick { get; set; }

    /// <summary>The colour of its names and lines.</summary>
    public string? Stroke { get; set; }

    internal virtual ChartAxisItem Item(ChartReader inside) => new()
    {
        Key = DataKey,
        IsNumber = Type is { } type ? type == Chart.AxisType.Number : null,
        Hide = Hide == true,
        HasLine = AxisLine != false,
        HasTickLines = TickLine != false,
        HasTicks = Tick?.IsNothing != true,
        Tick = Tick?.Draw,
        TickMargin = TickMargin ?? 2,
        TickCount = TickCount ?? 5,
        Gap = MinTickGap ?? 5,
        Format = TickFormatter is { } said ? value => said.Say(value, 0) : null,
        Stroke = Stroke,
        Labels = inside.Labels,
    };
}
