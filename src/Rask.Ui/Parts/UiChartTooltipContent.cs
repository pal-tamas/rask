namespace Rask;

/// <summary>shadcn's <c>ChartTooltipContent</c>: what the row under the pointer is called, and each series with its number.</summary>
public sealed partial class UiChartTooltipContent : UiBlock
{
    // The row that is drawn now: this one component draws the tooltip of every row, and the browser shows the one that is meant.
    private ChartTooltipProps? _row;

    /// <summary>Which word of the config names a series: a member of the row, or the word itself.</summary>
    public ChartKey? NameKey { get; set; }

    /// <summary>Which word of the config is the heading: a member of the row, or the word itself.</summary>
    public ChartKey? LabelKey { get; set; }

    /// <summary>Classes for the heading.</summary>
    public string? LabelClassName { get; set; }

    /// <summary>The colour of every square. Each series' own when unset.</summary>
    public string? Color { get; set; }

    /// <summary>What the heading says.</summary>
    public ChartFormat? LabelFormatter { get; set; }

    /// <summary>What stands in a line, in place of its square, its name and its number.</summary>
    public ChartDrawn<ChartTooltipItem>? Formatter { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private bool NestLabel => _row is { Payload.Count: 1 } && Indicator is not null;

    private IEnumerable<ChartLine> Payload => _row!.Payload.Select(said => ChartLine.Of(said, NameKey, said.Name, Color ?? said.RowColor ?? said.Color));

    private Component? TooltipLabel
    {
        get
        {
            if (HideLabel == true || _row is not { Payload: [var first, ..] } row)
            {
                return null;
            }

            var words = LabelKey is null && Named(row.Label) is { } named ? ChartScope.Here.Config.GetValueOrDefault(named)?.Label ?? named : ChartLine.Of(first, LabelKey, first.DataKey, null).ItemConfig?.Label;
            words = LabelFormatter is { } format ? format.Say(row, row.Index) : words;
            return words is null ? null : Div.Class(UiLook.ChartTooltipContentDiv, LabelClassName)[words];
        }
    }

    // A row's own name, which a number is none of: then the series says what it is.
    private static string? Named(object? label) => label switch
    {
        string word => word,
        DateOnly day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), // as the axis writes it
        null => null,
        not Enum when Convert.GetTypeCode(label) is >= TypeCode.SByte and <= TypeCode.Decimal => null,
        _ => Convert.ToString(label, CultureInfo.CurrentCulture),
    };

    private Component Outlet(Func<Component?> drawn) => ChartTooltipRows.Each(row =>
    {
        if (row.Payload.Count == 0)
        {
            return null;
        }

        _row = row;
        try
        {
            return drawn();
        }
        finally
        {
            _row = null;
        }
    });

    private Component? FormatterDrawn(ChartLine line) => Formatter?.Draw?.Invoke(new(line.Said, _row!.Payload.ToList().IndexOf(line.Said), _row.Index)) as Component;
}
