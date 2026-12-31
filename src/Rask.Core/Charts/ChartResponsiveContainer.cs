using System.Globalization;
using Rask.Core.Components;

namespace Rask.Core.Charts;

/// <summary>The box a chart fills: recharts' <c>ResponsiveContainer</c>. The browser says how large it is, and the chart is drawn for that.</summary>
public sealed partial class ChartResponsiveContainer : Component
{
    private const double Most = 16384;

    private ChartSize? _measured;

    /// <summary>What it is drawn for before a browser has measured it. 320 by 200 when unset.</summary>
    public ChartSize? InitialDimension { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Class("recharts-responsive-container").Style("width:100%;height:100%;min-width:0")[
            Div.Data(("rask-measure", "")).Style("width:100%;height:100%")[
                Field(_measured, Measured),
                Context.Provide(_measured ?? InitialDimension ?? new ChartSize(320, 200))[Children ?? []]
            ]
        ];

    private void Measured(string size) => _measured = Size(size) ?? _measured;

    /// <summary>The field the runtime writes a box's size in, as <c>rask-measure</c> asks for it.</summary>
    internal static HTMLInputElement<string> Field(ChartSize? said, Action<string> measured) =>
        Markup.Input.Value(said is null ? "" : string.Create(CultureInfo.InvariantCulture, $"{said.Width:R} {said.Height:R}")).OnInput(measured).Type(InputType.Hidden).Data(("rask-unguarded", ""));

    /// <summary>What a browser wrote in it; null for anything that is not two sizes a box could have.</summary>
    internal static ChartSize? Size(string size) =>
        size.Split(' ') is [var wide, var high]
        && double.TryParse(wide, NumberStyles.Float, CultureInfo.InvariantCulture, out var width) && double.TryParse(high, NumberStyles.Float, CultureInfo.InvariantCulture, out var height)
        && width is > 0 and <= Most && height is > 0 and <= Most ? new(width, height) : null;
}
