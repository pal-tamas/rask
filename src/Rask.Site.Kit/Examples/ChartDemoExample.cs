namespace Rask.Site.Kit;

public sealed partial class ChartDemoExample : Component
{
    private static readonly Ui.ChartConfig ChartConfig = new()
    {
        ["views"] = new() { Label = "Page Views" },
        ["desktop"] = new() { Label = "Desktop", Color = "var(--chart-2)" },
        ["mobile"] = new() { Label = "Mobile", Color = "var(--chart-1)" },
    };

    private bool _isMobile;

    protected override Component? Render() =>
        Ui.Card.Class("py-0 pb-4")[
            Ui.CardHeader.Class("flex flex-col items-stretch border-b p-0! sm:flex-row")[
                Div.Class("flex flex-1 flex-col justify-center gap-1 px-6 pt-4 pb-3 sm:py-0!")[
                    Ui.CardTitle["Bar Chart - Interactive"],
                    Ui.CardDescription["Showing total visitors for the last 3 months"]
                ],
                Div.Class("flex")[Total("desktop", false), Total("mobile", true)]
            ],
            Ui.CardContent.Class("px-2 sm:p-6")[
                Ui.ChartContainer.Config(ChartConfig).Class("aspect-auto h-[250px] w-full")[
                    Chart.BarChart.Data(ChartData).Margin(left: 12, right: 12)[
                        Chart.CartesianGrid.Vertical(false),
                        Chart.XAxis.DataKey((ChartRow row) => row.Date).TickLine(false).AxisLine(false).TickMargin(8).MinTickGap(32).TickFormatter((DateOnly value) => $"{value:MMM d}"),
                        Ui.ChartTooltip.Content(Ui.ChartTooltipContent.Class("w-[150px]").NameKey("views").LabelFormatter((DateOnly value) => $"{value:MMM d, yyyy}")),
                        _isMobile
                            ? Chart.Bar.DataKey((ChartRow row) => row.Mobile).Fill("var(--color-mobile)")
                            : Chart.Bar.DataKey((ChartRow row) => row.Desktop).Fill("var(--color-desktop)")
                    ]
                ]
            ]
        ];

    private Component Total(string chart, bool isMobile) =>
        Button.Type(ButtonType.Button).Data("active", _isMobile == isMobile ? "true" : "false").OnClick(() => _isMobile = isMobile)
            .Class("relative z-30 flex flex-1 flex-col justify-center gap-1 border-t px-6 py-4 text-left even:border-l data-[active=true]:bg-muted/50 sm:border-t-0 sm:border-l sm:px-8 sm:py-6")[
            Span.Class("text-xs text-muted-foreground")[ChartConfig[chart].Label],
            Span.Class("text-lg leading-none font-bold sm:text-3xl")[$"{ChartData.Sum(row => isMobile ? row.Mobile : row.Desktop):N0}"]
        ];

    private static readonly ChartRow[] ChartData =
    [
        new(new(2024, 4, 1), 222, 150),
        new(new(2024, 4, 2), 97, 180),
        new(new(2024, 4, 3), 167, 120),
        new(new(2024, 4, 4), 242, 260),
        new(new(2024, 4, 5), 373, 290),
        new(new(2024, 4, 6), 301, 340),
        new(new(2024, 4, 7), 245, 180),
        new(new(2024, 4, 8), 409, 320),
        new(new(2024, 4, 9), 59, 110),
        new(new(2024, 4, 10), 261, 190),
        new(new(2024, 4, 11), 327, 350),
        new(new(2024, 4, 12), 292, 210),
        new(new(2024, 4, 13), 342, 380),
        new(new(2024, 4, 14), 137, 220),
        new(new(2024, 4, 15), 120, 170),
        new(new(2024, 4, 16), 138, 190),
        new(new(2024, 4, 17), 446, 360),
        new(new(2024, 4, 18), 364, 410),
        new(new(2024, 4, 19), 243, 180),
        new(new(2024, 4, 20), 89, 150),
        new(new(2024, 4, 21), 137, 200),
        new(new(2024, 4, 22), 224, 170),
        new(new(2024, 4, 23), 138, 230),
        new(new(2024, 4, 24), 387, 290),
        new(new(2024, 4, 25), 215, 250),
        new(new(2024, 4, 26), 75, 130),
        new(new(2024, 4, 27), 383, 420),
        new(new(2024, 4, 28), 122, 180),
        new(new(2024, 4, 29), 315, 240),
        new(new(2024, 4, 30), 454, 380),
    ];

    private sealed record ChartRow(DateOnly Date, int Desktop, int Mobile);
}
