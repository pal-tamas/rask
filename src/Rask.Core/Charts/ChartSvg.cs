namespace Rask.Core.Components;

/// <summary>The words SVG has for a line and a colour, as attributes.</summary>
internal static class ChartSvg
{
    internal static IReadOnlyList<(string, string)> Of(double? fillOpacity, double? strokeWidth, string? dashes = null, double? dashoffset = null, string? fill = null, string? stroke = null, double? fontSize = null)
    {
        var said = new List<(string, string)>();
        Say("fill", fill);
        Say("fill-opacity", Number(fillOpacity));
        Say("stroke", stroke);
        Say("stroke-width", Number(strokeWidth));
        Say("stroke-dasharray", dashes);
        Say("stroke-dashoffset", Number(dashoffset));
        Say("font-size", Number(fontSize));
        return said;

        void Say(string name, string? value)
        {
            if (value is not null)
            {
                said.Add((name, value));
            }
        }

        static string? Number(double? value) => value is { } number ? ChartNode.Number(number) : null;
    }
}
