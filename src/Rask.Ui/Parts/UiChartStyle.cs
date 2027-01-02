namespace Rask;

/// <summary>shadcn's <c>ChartStyle</c>: the config's colours as variables of the chart, <c>--color-desktop</c>, in the light and in the dark.</summary>
public sealed partial class UiChartStyle : Component
{
    /// <summary>The chart they are for.</summary>
    public string? Id { get; set; }

    /// <summary>Where the colours are said.</summary>
    public Ui.ChartConfig? Config { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var coloured = (Config ?? []).Where(static said => (said.Value.Color ?? said.Value.Theme?.Light) is not null).ToList();
        return coloured.Count == 0 ? null : Markup.Style[Raw.Value(Theme("", static said => said.Theme?.Light ?? said.Color) + Theme(".dark ", static said => said.Theme?.Dark ?? said.Color))];

        string Theme(string under, Func<Ui.ChartConfigItem, string?> colour) =>
            $"{under}[data-chart={Name(Id ?? "")}]{{{string.Concat(coloured.Select(said => $"--color-{Name(said.Key)}:{Plain(colour(said.Value))};"))}}}";
    }

    // What ends a rule, or the element it stands in, is no part of a name or a colour.
    private static string Name(string said) => string.Concat(said.Where(static c => char.IsLetterOrDigit(c) || c is '-' or '_'));

    private static string Plain(string? colour) => string.Concat((colour ?? "").Where(static c => c is not ('<' or '>' or '{' or '}' or ';')));
}
