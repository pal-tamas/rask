using System.Globalization;
using System.Text.Json.Nodes;

namespace Rask.Core.Charts;

/// <summary>What the browser needs to follow the pointer over a chart with no word from the server (rask-hooks/chart.ts): where the rows are, and what goes to the one under it.</summary>
internal sealed class ChartHover
{
    private readonly JsonObject _said = [];

    internal string Said => _said.ToJsonString();

    /// <summary>Rows along an axis: the nearest one is meant while the pointer is in the plot.</summary>
    internal void Straight(IEnumerable<double> places, bool isDown, (double X, double Y, double Width, double Height) plot)
    {
        _said["at"] = Numbers(places);
        _said["down"] = isDown;
        _said["box"] = Numbers([plot.X, plot.Y, plot.Width, plot.Height]);
    }

    /// <summary>Rows around a middle: by the angle, or, <paramref name="isRadial" />, by how far out the pointer is.</summary>
    internal void Round(IEnumerable<double> places, bool isRadial, double cx, double cy, double inner, double outer, IEnumerable<(double X, double Y)> tips)
    {
        _said["at"] = Numbers(places);
        _said["radial"] = isRadial;
        _said["round"] = Numbers([cx, cy, inner, outer]);
        Tips(tips);
    }

    /// <summary>Rows that are shapes: the one under the pointer is meant, and its tooltip stands in its middle.</summary>
    internal void Tips(IEnumerable<(double X, double Y)> tips) => _said["tips"] = new JsonArray([.. tips.Select(static tip => (JsonNode)Numbers([tip.X, tip.Y]))]);

    /// <summary>An element that is seen while a row is meant, with what it says for each.</summary>
    internal ChartNode Moves(string name, ChartNode node, params ReadOnlySpan<object> sets)
    {
        var all = new JsonObject();
        for (var i = 0; i < sets.Length; i += 2)
        {
            all[(string)sets[i]] = new JsonArray([.. ((IEnumerable<string?>)sets[i + 1]).Select(static value => (JsonNode?)value)]);
        }

        if (_said["moves"] is not JsonObject moves)
        {
            _said["moves"] = moves = [];
        }

        moves[name] = all;
        return node.With("data-rask-chart-part", name).With("visibility", "hidden");
    }

    private static JsonArray Numbers(IEnumerable<double> all) => new([.. all.Select(static n => (JsonNode)double.Parse(n.ToString("F3", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture))]);
}
