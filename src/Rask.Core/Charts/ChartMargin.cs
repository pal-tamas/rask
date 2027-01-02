namespace Rask.Core.Components;

/// <summary>How many pixels are free around a chart.</summary>
/// <param name="Top">Over it.</param>
/// <param name="Right">After it.</param>
/// <param name="Bottom">Under it.</param>
/// <param name="Left">Before it. Less than nothing where an axis has more room than its names need.</param>
public sealed record ChartMargin(double Top, double Right, double Bottom, double Left);
