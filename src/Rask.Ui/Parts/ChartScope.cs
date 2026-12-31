namespace Rask;

/// <summary>What a chart's container tells the tooltip and the legend in it.</summary>
internal sealed record ChartScope(Ui.ChartConfig Config)
{
    internal static ChartScope Here => Context.Get<ChartScope>() ?? throw new InvalidOperationException("Ui.ChartTooltipContent and Ui.ChartLegendContent are written in a chart of Ui.ChartContainer, which knows what the series are called.");
}

/// <summary>One line of a tooltip or a legend: the series, and what the config says of it.</summary>
internal sealed record ChartLine(ChartPayload Said, Ui.ChartConfigItem? ItemConfig, string? IndicatorColor)
{
    internal string Name => Said.Name;

    internal object? Value => Said.Value;

    internal string? Color => Said.Color;

    // shadcn's getPayloadConfigFromPayload: what the config says under the row's own word, else under the key.
    internal static ChartLine Of(ChartPayload said, ChartKey? key, string otherwise, string? colour)
    {
        var config = ChartScope.Here.Config;
        var word = key?.In(said.Row) ?? otherwise;
        return new(said, config.GetValueOrDefault(word) ?? (key is null ? null : config.GetValueOrDefault(key.Name)), colour);
    }
}
