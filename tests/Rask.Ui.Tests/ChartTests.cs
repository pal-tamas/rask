using System.Globalization;
using System.Text.Json;
using Rask.Testing;

namespace UiTests;

public sealed partial class ChartTests : ComponentTest
{
    private static readonly Ui.ChartConfig Config = new()
    {
        ["desktop"] = new() { Label = "Desktop", Color = "#2563eb" },
        ["mobile"] = new() { Label = "Mobile", Theme = new("#60a5fa", "#93c5fd"), Icon = Lucide.Monitor },
        ["chrome"] = new() { Label = "Chrome" },
        ["safari"] = new() { Label = "Safari" },
    };

    private static readonly Visit[] Visits = [new("January", 1860, 80), new("February", 305, 200), new("March", 237, null)];

    private static readonly Share[] Shares = [new("safari", 200, "red"), new("chrome", 275, "blue")];

    [Fact]
    public void A_bar_stands_for_each_row_under_recharts_names()
    {
        var page = Render(() => Bars());

        var svg = page.Find("svg.recharts-surface");

        Assert.Equal("0 0 320 200", svg.Attribute("viewBox"));
        Assert.Equal("application", svg.Attribute("role"));
        Assert.Equal("0", svg.Attribute("tabindex"));
        Assert.Equal(5, page.FindAll(".recharts-rectangle[fill]").Count);
        Assert.Equal(["Jan", "Feb", "Mar"], page.FindAll(".recharts-cartesian-axis-tick-value").Select(static t => t.TextContent));
    }

    [Fact]
    public async Task It_is_drawn_again_for_the_box_a_browser_measured()
    {
        var page = Render(() => Bars());

        await page.On(".recharts-responsive-container > div > input").Input("640 360");

        Assert.Equal("0 0 640 360", page.Find("svg.recharts-surface").Attribute("viewBox"));
    }

    [Fact]
    public async Task What_is_no_size_changes_nothing()
    {
        var page = Render(() => Bars());

        await page.On(".recharts-responsive-container > div > input").Input("-4 many");

        Assert.Equal("0 0 320 200", page.Find("svg.recharts-surface").Attribute("viewBox"));
    }

    [Fact]
    public void Each_row_has_its_tooltip_and_the_browser_shows_the_one_that_is_meant()
    {
        var page = Render(() => Bars());

        var tips = page.FindAll("[data-rask-chart-tip]");

        Assert.Equal(3, tips.Count);
        Assert.All(tips, static tip => Assert.NotNull(tip.Attribute("hidden")));
        Assert.StartsWith("JanuaryDesktop", tips[0].TextContent, StringComparison.Ordinal);
        Assert.Contains(1860.ToString("#,0.###", CultureInfo.CurrentCulture), tips[0].TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Mobile", tips[2].TextContent, StringComparison.Ordinal); // a row with no number there
    }

    [Fact]
    public void Where_the_rows_are_is_told_to_the_browser()
    {
        var page = Render(() => Bars());

        var said = JsonDocument.Parse(page.Find("[data-rask-chart]").Attribute("data-rask-chart")!).RootElement;

        Assert.Equal(3, said.GetProperty("at").GetArrayLength());
        Assert.Equal(1, said.GetProperty("start").GetInt32());
        Assert.Equal(3, said.GetProperty("moves").GetProperty("cursor").GetProperty("d").GetArrayLength());
    }

    [Fact]
    public void A_series_with_an_icon_shows_it_in_the_legend_and_in_every_tooltip()
    {
        var page = Render(() => Bars());

        Assert.Single(page.FindAll(".recharts-legend-wrapper svg"));
        Assert.Equal(2, page.FindAll("[data-rask-chart-tip] svg").Count);
        Assert.Equal("DesktopMobile", page.Find(".recharts-legend-wrapper").TextContent);
    }

    [Fact]
    public void A_day_heads_its_tooltip_as_the_axis_writes_it_and_a_number_leaves_that_to_the_series()
    {
        Component Heading<T>(Func<Visit, T> names) => Ui.ChartContainer.Config(Config)[
            Chart.BarChart.Data(Visits)[Chart.XAxis.DataKey(names), Ui.ChartTooltip.Content(Ui.ChartTooltipContent), Chart.Bar.DataKey((Visit v) => v.Desktop)]];

        var days = Render(() => Heading(static visit => new DateOnly(2024, 7, visit.Month.Length)));
        var numbers = Render(() => Heading(static visit => visit.Month.Length));

        Assert.StartsWith("2024-07-07Desktop", days.FindAll("[data-rask-chart-tip]")[0].TextContent, StringComparison.Ordinal);
        Assert.StartsWith("DesktopDesktop", numbers.FindAll("[data-rask-chart-tip]")[0].TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pies_legend_names_each_slice_by_its_row()
    {
        var page = Render(() => Ui.ChartContainer.Config(Config)[
            Chart.PieChart[Chart.Pie.Data(Shares).DataKey((Share s) => s.Visitors).Fill((Share s) => s.Fill), Ui.ChartLegend.Content(Ui.ChartLegendContent.NameKey((Share s) => s.Browser))]]);

        Assert.Equal("SafariChrome", page.Find(".recharts-legend-wrapper").TextContent);
    }

    [Fact]
    public void Its_colours_are_variables_in_the_light_and_in_the_dark()
    {
        var page = Render(() => Bars());

        var style = page.Find("style").TextContent;

        Assert.Contains("--color-desktop:#2563eb;--color-mobile:#60a5fa;", style, StringComparison.Ordinal);
        Assert.Contains(".dark [data-chart=chart-visits]{--color-desktop:#2563eb;--color-mobile:#93c5fd;}", style, StringComparison.Ordinal);
    }

    [Fact]
    public void A_colour_can_end_neither_its_rule_nor_its_element()
    {
        var page = Render(() => Ui.ChartStyle.Id("x").Config(new() { ["a"] = new() { Color = "red;}</style><script>" } }));

        Assert.Empty(page.FindAll("script"));
        Assert.Contains("--color-a:red/stylescript;", page.Find("style").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_slice_has_the_colour_and_the_name_its_row_says()
    {
        var page = Render(() => Ui.ChartContainer.Config(Config)[
            Chart.PieChart[
                Ui.ChartTooltip.Content(Ui.ChartTooltipContent.HideLabel()),
                Ui.ChartLegend.Content(Ui.ChartLegendContent.NameKey((Share s) => s.Browser)),
                Chart.Pie.Data(Shares).DataKey((Share s) => s.Visitors).NameKey((Share s) => s.Browser).Fill((Share s) => s.Fill)
            ]
        ]);

        Assert.Equal(["red", "blue"], page.FindAll(".recharts-sector").Select(static s => s.Attribute("fill")));
        Assert.Equal(["Safari200", "Chrome275"], page.FindAll("[data-rask-chart-tip]").Select(static t => t.TextContent));
        Assert.Equal("ChromeSafari", page.Find(".recharts-legend-wrapper").TextContent); // by name, as recharts has them
    }

    [Fact]
    public void A_bar_the_page_draws_itself_keeps_what_isnt_said_again()
    {
        var page = Render(() => Ui.ChartContainer.Config(Config)[
            Chart.BarChart.Data(Visits)[Chart.Bar.DataKey((Visit v) => v.Desktop).Fill("red").Shape(static bar => Chart.Rectangle.Props(bar).FillOpacity(bar.Index == 0 ? 0.8 : null))]
        ]);

        var bars = page.FindAll(".recharts-rectangle");

        Assert.All(bars, static bar => Assert.Equal("red", bar.Attribute("fill")));
        Assert.Equal(["0.8", null, null], bars.Select(static bar => bar.Attribute("fill-opacity")));
    }

    private static Component Bars() => Ui.ChartContainer.Id("visits").Config(Config)[
        Chart.BarChart.Data(Visits)[
            Chart.XAxis.DataKey((Visit v) => v.Month).TickFormatter((string month) => month[..3]),
            Ui.ChartTooltip.Content(Ui.ChartTooltipContent).DefaultIndex(1),
            Ui.ChartLegend.Content(Ui.ChartLegendContent),
            Chart.Bar.DataKey((Visit v) => v.Desktop).Fill("var(--color-desktop)").Radius(4),
            Chart.Bar.DataKey((Visit v) => v.Mobile).Fill("var(--color-mobile)").Radius(4)
        ]
    ];

    private sealed record Visit(string Month, int Desktop, int? Mobile);

    private sealed record Share(string Browser, int Visitors, string Fill);
}
