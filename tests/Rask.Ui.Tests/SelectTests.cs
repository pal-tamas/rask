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

public sealed partial class SelectTests : MarkupTest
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

    // What is picked is written at once, and told; what is held already is no change.
    [Theory]
    [InlineData("select")]
    [InlineData("combobox")]
    [InlineData("radio")]
    public async Task A_pick_is_in_the_member_at_once_and_one_it_holds_already_tells_nobody(string control)
    {
        var heard = new List<Size>();
        var page = Render(() => Form.Model(_box).OnSubmit(static _ => { })[control switch
        {
            "select" => Ui.Select.Bind(() => _box.Size).AfterBind(heard.Add),
            "combobox" => Ui.Combobox.Bind(() => _box.Size).Items([Size.Tiny, Size.Large]).AfterBind(heard.Add),
            _ => (Component)Ui.RadioGroup.Bind(() => _box.Size).AfterBind(heard.Add)[Ui.RadioGroupItem.Value(Size.Tiny).Id("tiny"), Ui.RadioGroupItem.Value(Size.Large).Id("large")],
        }]);

        await Pick(Size.Large, "large");
        var held = heard.Count;
        await Pick(Size.Tiny, "tiny");
        await Pick(Size.Tiny, "tiny");

        Assert.Equal((0, Size.Tiny), (held, _box.Size));
        Assert.Equal([Size.Tiny], heard);

        Task Pick(Size size, string id) => control is "radio"
            ? page.On("#" + id).Raise("change", "{\"value\":\"" + size + "\"}")
            : page.On("[role=\"option\"]:has-text(\"" + (size is Size.Large ? "Large" : control is "select" ? "Very small" : "Tiny") + "\")").Click();
    }

    // A filter over what the rows hold: a first row that chooses nothing, and the chosen one named though no row holds it any more.
    [Fact]
    public async Task Rows_of_a_source_are_asked_for_and_the_chosen_one_is_named_wherever_it_stands()
    {
        var companies = new Companies(120);
        companies.Archived.Add(7);
        var order = new Freight { Company = 7 };
        var page = Render(() => Ui.Select.Bind(() => order.Company).Placeholder("All").Items(companies.Source()));
        var (held, first) = (page.TextOf("[data-slot=\"select-value\"]"), Rows(page)[..4]);

        await page.On($"[data-rask-list-text=\"{Companies.NameOf(2)}\"]").Click();
        var chosen = order.Company;
        await page.On("[data-rask-list-text=\"All\"]").Click();

        Assert.Equal(Companies.NameOf(7), held);
        Assert.Equal(["All", Companies.NameOf(7), Companies.NameOf(1), Companies.NameOf(2)], first);
        Assert.Equal((2, null), (chosen, order.Company));
        Assert.Equal(("", 0, 49, "7"), Assert.Single(companies.Asked)); // the row that chooses nothing is one of the page's fifty
    }

    [Fact]
    public async Task A_source_goes_on_where_its_last_page_ended()
    {
        var companies = new Companies(120);
        var order = new Freight();
        var page = Render(() => Ui.Select.Bind(() => order.Company).Items(companies.Source()));

        await page.On("[data-rask-list-window]").Raise("scroll", """{"target":{"scrollTop":3000,"clientHeight":252,"scrollHeight":3388}}""");

        Assert.Equal((49, "121"), (companies.Asked[1].Skip, page.FindAll("[role=\"option\"]")[0].Attribute("aria-setsize")));
        Assert.Contains(Companies.NameOf(109), Rows(page));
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
