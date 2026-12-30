namespace Rask;

/// <summary>The numbers of a slider: its ends, its step, and where a value stands between them.</summary>
internal sealed record SliderTrack(double Min, double Max, double Step, bool Vertical, bool Off)
{
    internal static string Text(double value) => Exact(value).ToString("0.############", CultureInfo.InvariantCulture);

    /// <summary>The decimal the number is written as: 0.3, not the nearest a double holds.</summary>
    internal static decimal Exact(double value) => decimal.Parse(value.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);

    private double Part(double value) => Max > Min ? Math.Clamp((value - Min) / (Max - Min), 0, 1) : 0;

    // Kept on the scale and in order, as the browser keeps what is dragged.
    internal double[] Kept(IEnumerable<double> values) => [.. values.Select(value => Math.Clamp(value, Min, Max)).Order()];

    /// <summary>Where the filled part and each thumb stand, 0 to 1. The browser goes on writing them (rask-hooks/slider.ts).</summary>
    internal string Stands(double[] values) =>
        "--from:" + (values.Length > 1 ? Text(Part(values[0])) : "0") + ";--to:" + Text(Part(values[^1])) + string.Concat(values.Select((value, at) => string.Create(CultureInfo.InvariantCulture, $";--at-{at}:") + Text(Part(value))));
}
