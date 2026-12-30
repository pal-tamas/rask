using System.Globalization;
using Rask.Testing;

namespace UiTests;

public sealed class Mix
{
    public int Volume { get; set; } = 30;

    public decimal? Share { get; set; }

    public double[] Band { get; set; } = [0.25, 0.75];
}

/// <summary>A page that keeps the member itself, in no form.</summary>
public sealed partial class MixPage : Component
{
    private int Volume { get; set; } = 30;

    protected override Component? Render() => Div[Ui.Slider.Bind(() => Volume), Output[Volume]];
}

public sealed partial class SliderTests : ComponentTest
{
    private readonly Mix _mix = new();

    private static Task Move(Rendered page, int thumb, string to) => page.On("[style=\"--at:var(--at-" + thumb.ToString(CultureInfo.InvariantCulture) + ")\"] input").Raise("change", "{\"value\":\"" + to + "\"}");

    [Fact]
    public async Task A_number_is_written_where_the_thumb_is_let_go()
    {
        var page = Render(() => Ui.Slider.Bind(() => _mix.Volume).Step(5));

        await Move(page, 0, "45");

        Assert.Equal(45, _mix.Volume);
        Assert.Contains("--to:0.45", page.Find("[data-slot=\"slider\"]").Attribute("style"), StringComparison.Ordinal);
        Assert.Equal("5", page.Find("input").Attribute("step"));
    }

    [Fact]
    public async Task A_thumb_never_passes_its_neighbour_nor_the_end()
    {
        var page = Render(() => Ui.Slider.Bind(() => _mix.Band).Max(1).Step(0.01));

        await Move(page, 0, "0.9");
        var first = _mix.Band.ToArray();
        await Move(page, 1, "7");

        Assert.Equal([0.75, 0.75], first);
        Assert.Equal([0.75, 1], _mix.Band);
    }

    [Fact]
    public async Task What_the_page_says_elsewhere_of_its_own_member_follows_the_control()
    {
        var page = Render(new MixPage());

        await Move(page, 0, "80");

        Assert.Equal("80", page.TextOf("output"));
    }

    [Fact]
    public async Task What_is_no_number_moves_nothing()
    {
        var page = Render(() => Ui.Slider.Bind(() => _mix.Volume));

        await Move(page, 0, "loud");

        Assert.Equal(30, _mix.Volume);
    }

    [Fact]
    public async Task An_empty_member_stands_at_the_start_and_takes_a_decimal()
    {
        var page = Render(() => Ui.Slider.Bind(() => _mix.Share).Max(1).Step(0.1));
        var before = page.Find("input").Attribute("value");

        await Move(page, 0, "0.3");

        Assert.Equal("0", before);
        Assert.Equal(0.3m, _mix.Share);
    }

    [Fact]
    public void Its_numbers_are_the_browsers_whatever_the_language()
    {
        var was = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("hu-HU");
        try
        {
            var page = Render(() => Ui.Slider.Bind(() => _mix.Band).Max(1).Step(0.05));

            Assert.Contains("--from:0.25;--to:0.75", page.Html, StringComparison.Ordinal);
            Assert.Equal("0 1 0", page.Find("[data-slot=\"slider\"]").Attribute("data-rask-slider"));
        }
        finally
        {
            CultureInfo.CurrentCulture = was;
        }
    }
}
