using System.ComponentModel.DataAnnotations;
using Rask.Testing;

namespace UiTests;

public enum Size { [Display(Name = "Very small")] Tiny, Large }

public sealed class Box
{
    public Size Size { get; set; } = Size.Large;

    public Size? Lid { get; set; }

    public string? Colour { get; set; }
}

public sealed partial class SelectTests : ComponentTest
{
    private readonly Box _box = new();

    private static string[] Rows(Rendered page) => [.. page.FindAll("[role=\"option\"]").Select(static row => row.TextContent.Trim())];

    [Fact]
    public async Task An_enum_offers_its_values_by_their_names_and_a_press_writes_one()
    {
        var page = Render(() => Ui.Select.Bind(() => _box.Size));

        await page.On("[data-rask-list-text=\"Very small\"]").Click();

        Assert.Equal(["Very small", "Large"], Rows(page));
        Assert.Equal(Size.Tiny, _box.Size);
        Assert.Equal("Very small", page.TextOf("[data-slot=\"select-value\"]"));
    }

    [Fact]
    public async Task A_member_that_may_be_left_empty_has_a_first_row_that_chooses_nothing()
    {
        _box.Lid = Size.Large;
        var page = Render(() => Ui.Select.Bind(() => _box.Lid).Placeholder("No lid"));

        await page.On("[data-rask-list-text=\"No lid\"]").Click();

        Assert.Equal(["No lid", "Very small", "Large"], Rows(page));
        Assert.Null(_box.Lid);
        Assert.Equal("No lid", page.TextOf("[data-slot=\"select-value\"]"));
    }

    [Fact]
    public async Task Written_parts_take_the_place_of_the_drawn_ones()
    {
        var page = Render(() => Ui.Select.Bind(() => _box.Colour)[
            Ui.SelectTrigger.Sm[Ui.SelectValue.Placeholder("Colour")],
            Ui.SelectContent[
                Ui.SelectGroup[
                    Ui.SelectLabel["Warm"],
                    Ui.SelectItem["Red"],
                    Ui.SelectItem.Disabled()["Orange"]]]]);

        await page.On("[data-rask-list-text=\"Red\"]").Click();

        Assert.Equal("Red", _box.Colour);
        Assert.Contains("data-size=\"sm\"", page.Html, StringComparison.Ordinal);
        Assert.Single(page.FindAll("[aria-disabled=\"true\"]"));
    }

    [Fact]
    public void It_says_what_it_is_to_a_screen_reader()
    {
        var page = Render(() => Ui.Field.Bind(() => _box.Size));

        var button = page.Find("button[role=\"combobox\"]");
        Assert.Equal("listbox", button.Attribute("aria-haspopup"));
        Assert.Equal("f-size-label", button.Attribute("aria-labelledby"));
        Assert.Equal("true", page.Find("[data-rask-list-text=\"Large\"]").Attribute("aria-selected"));
    }

    [Fact]
    public void The_words_it_says_by_itself_are_the_readers()
    {
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("hu-HU");
        try
        {
            var page = Render(() => Ui.Select.Bind(() => _box.Lid));

            Assert.Equal("Válasszon…", page.TextOf("[data-slot=\"select-value\"]"));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
        }
    }
}
