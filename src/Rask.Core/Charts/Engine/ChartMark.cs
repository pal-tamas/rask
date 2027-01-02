namespace Rask.Core;

/// <summary>What the parts of a chart say, before anything is laid out: a part hands its own over, and the engine knows no component.</summary>
internal enum ChartMark
{
    Bar,
    Area,
    Line,
    Radar,
    RadialBar,
    Pie,
}
