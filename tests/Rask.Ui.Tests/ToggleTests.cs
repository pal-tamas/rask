using Rask.Testing;

namespace UiTests;

public sealed class Text
{
    public bool Bold { get; set; }

    public string Align { get; set; } = "left";

    public string? Tone { get; set; }

    public string[] Marks { get; set; } = [];

    public Size Size { get; set; } = Size.Large;
}

public sealed partial class ToggleTests : ComponentTest
{
    private readonly Text _text = new();

    private static string[] Pressed(Rendered page) => [.. page.FindAll("[aria-pressed=\"true\"]").Select(static button => button.TextContent.Trim())];

    private static Task Press(Rendered page, string words) => page.On("[aria-label=\"" + words + "\"]").Click();

    [Fact]
    public async Task A_toggle_writes_its_member_and_says_it_is_pressed()
    {
        var page = Render(() => Ui.Toggle.Bind(() => _text.Bold)["Bold"]);

        await page.On("button").Click();

        Assert.True(_text.Bold);
        Assert.Equal("true", page.Find("button").Attribute("aria-pressed"));
        Assert.Equal("true", page.Find("button").Attribute("data-rask-pressed"));
    }

    [Fact]
    public async Task A_page_that_says_what_a_toggle_is_and_hears_it_keeps_it()
    {
        var (bold, heard, refuses) = (false, new List<bool>(), true);
        var page = Render(() => Ui.Toggle.Pressed(bold).OnPressedChange(on => { heard.Add(on); bold = on && !refuses; })["Bold"]);

        await page.On("button").Click();
        var refused = Pressed(page);
        refuses = false;
        await page.On("button").Click();

        Assert.Empty(refused);
        Assert.Equal(["Bold"], Pressed(page));
        Assert.Equal([true, true], heard);
    }

    [Fact]
    public async Task A_toggle_that_is_only_listened_to_keeps_its_own_state_and_tells_it()
    {
        var heard = new List<bool>();
        var page = Render(() => Ui.Toggle.OnPressedChange(heard.Add)["Bold"]);

        await page.On("button").Click();
        await page.On("button").Click();
        await page.On("button").Click();

        Assert.Equal([true, false, true], heard);
        Assert.Equal(["Bold"], Pressed(page));
    }

    [Fact]
    public async Task A_toggle_bound_to_nothing_keeps_its_own_state()
    {
        var page = Render(() => Ui.Toggle.Pressed()["Bold"]);
        var first = Pressed(page);

        await page.On("button").Click();

        Assert.Equal(["Bold"], first);
        Assert.Empty(Pressed(page));
    }

    [Fact]
    public async Task One_of_a_group_is_pressed_and_pressed_again_it_stays_where_the_member_needs_one()
    {
        var page = Render(() => Ui.ToggleGroup.Bind(() => _text.Align)[Item("left"), Item("right")]);

        await Press(page, "right");
        await Press(page, "right");

        Assert.Equal("right", _text.Align);
        Assert.Equal(["right"], Pressed(page));
        Assert.NotNull(page.Find("[role=\"group\"]").Attribute("data-rask-pressed-one"));
    }

    [Fact]
    public async Task A_member_that_may_be_left_empty_is_emptied_by_the_same_press()
    {
        _text.Tone = "warm";
        var page = Render(() => Ui.ToggleGroup.Bind(() => _text.Tone)[Item("warm"), Item("cold")]);

        await Press(page, "warm");

        Assert.Null(_text.Tone);
    }

    [Fact]
    public async Task A_collection_takes_several()
    {
        var page = Render(() => Ui.ToggleGroup.Bind(() => _text.Marks)[Item("bold"), Item("italic")]);

        await Press(page, "italic");
        await Press(page, "bold");
        await Press(page, "italic");

        Assert.Equal(["bold"], _text.Marks);
        Assert.Null(page.Find("[role=\"group\"]").Attribute("data-rask-pressed-one"));
    }

    [Fact]
    public void An_enum_offers_its_values_and_a_group_says_its_look_to_each_item()
    {
        var page = Render(() => Ui.ToggleGroup.Bind(() => _text.Size).Outline.Sm.Spacing(0));

        var items = page.FindAll("[data-slot=\"toggle-group-item\"]");

        Assert.Equal(["Very small", "Large"], items.Select(static item => item.TextContent.Trim()));
        Assert.All(items, static item => Assert.Contains("ui-toggle-variant-outline", item.Attribute("class")!, StringComparison.Ordinal));
        Assert.All(items, static item => Assert.Equal("0", item.Attribute("data-spacing")));
        Assert.Equal(["Large"], Pressed(page));
    }

    [Fact]
    public void A_disabled_group_hears_no_press()
    {
        var page = Render(() => Ui.ToggleGroup.Bind(() => _text.Align).Disabled()[Item("left")]);

        Assert.NotNull(page.Find("button").Attribute("disabled"));
        Assert.Null(page.Find("button").Attribute("data-rask-on-click"));
    }

    private static UiToggleGroupItem Item(string value) => (UiToggleGroupItem)Ui.ToggleGroupItem.Value(value).Aria(("label", value))[value];
}
