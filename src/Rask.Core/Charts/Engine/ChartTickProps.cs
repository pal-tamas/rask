namespace Rask.Core;

/// <summary>What the name of a tick drawn by the page is handed.</summary>
/// <param name="X">Where it stands.</param>
/// <param name="Y">Where it stands.</param>
/// <param name="TextAnchor">Which end of its words stands there.</param>
/// <param name="Value">What it names.</param>
/// <param name="Index">Which row that is.</param>
public sealed record ChartTickProps(double X, double Y, string TextAnchor, object? Value, int Index);
