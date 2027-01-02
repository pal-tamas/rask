using System.Globalization;

namespace Rask.Core.Components;

/// <summary>Every row's tooltip. What draws one reads it with <c>Context.Get</c> and draws one for each; the browser shows the one that is meant.</summary>
/// <param name="Rows">One for each row.</param>
public sealed record ChartTooltipRows(IReadOnlyList<ChartTooltipProps> Rows)
{
    /// <summary>What a tooltip draws, once for each row of the chart it stands in.</summary>
    /// <param name="drawn">What it draws for one.</param>
    public static Component Each(Func<ChartTooltipProps, Component?> drawn)
    {
        ArgumentNullException.ThrowIfNull(drawn);
        IEnumerable<Component?> tips = (Context.Get<ChartTooltipRows>()?.Rows ?? []).Select(row => Markup.Div.Data(("rask-chart-tip", row.Index.ToString(CultureInfo.InvariantCulture))).Hidden(true)[drawn(row)]);
        return new Fragment(tips);
    }
}
