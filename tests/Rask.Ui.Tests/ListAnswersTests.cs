using System.Globalization;
using Rask.Testing;
using static UiTests.Companies;

namespace UiTests;

public sealed class Freight
{
    public Guid? Ticket { get; set; }

    public int[] Stops { get; set; } = [];

    public HashSet<int> Hubs { get; set; } = [];

    public ICollection<string> Labels { get; set; } = [];

    public string? Lane { get; set; }

    public int? Company { get; set; }
}

/// <summary>What a pick writes, of every kind a member holds, and what the control says of it afterwards.</summary>
public sealed partial class ListAnswersTests : ComponentTest
{
    private const string Field = "[role=\"combobox\"]";

    private static readonly ChoiceRow<int>[] Towns = [new(3, "Wien"), new(1, "Graz", "Styria"), new(2, "Linz")];

    private readonly Freight _order = new();

    private static string[] Rows(Rendered page) => [.. page.FindAll("[role=\"option\"]").Select(static row => row.Attribute("data-rask-list-text")!)];

    private static string[] Chips(Rendered page) => [.. page.FindAll("[data-rask-list-chips] > [data-slot=\"combobox-chip\"]").Select(static chip => chip.TextContent.Trim())];

    private static Task Pick(Rendered page, string words) => page.On("[data-rask-list-text=\"" + words + "\"]").Click();

    private static Task Type(Rendered page, string text) => page.On(Field).Raise("pause", "{\"value\":\"" + text + "\"}");

    [Fact]
    public async Task An_id_of_any_kind_is_written_as_it_is()
    {
        var ticket = Guid.NewGuid();
        var page = Render(() => Ui.Select.Bind(() => _order.Ticket).Items([new ChoiceRow<Guid>(ticket, "The first")]));

        await Pick(page, "The first");

        Assert.Equal(ticket, _order.Ticket);
    }

    [Fact]
    public async Task An_array_a_set_and_a_list_each_get_their_own_kind_back()
    {
        var stops = Render(() => Ui.Combobox.Bind(() => _order.Stops).Items(Towns));
        var hubs = Render(() => Ui.Combobox.Bind(() => _order.Hubs).Items(Towns));
        var labels = Render(() => Ui.Combobox.Bind(() => _order.Labels).Items(["Fragile", "Express"]));

        await Pick(stops, "Graz");
        await Pick(hubs, "Linz");
        await Pick(labels, "Express");
        await Pick(labels, "Fragile");

        Assert.Equal([1], _order.Stops);
        Assert.Equal([2], _order.Hubs);
        Assert.Equal(["Express", "Fragile"], _order.Labels);
        Assert.Equal(["Express", "Fragile"], Chips(labels));
    }

    [Fact]
    public async Task A_press_on_a_chosen_row_of_several_takes_it_off()
    {
        _order.Stops = [3, 1];
        var page = Render(() => Ui.Combobox.Bind(() => _order.Stops).Items(Towns));

        await Pick(page, "Wien");

        Assert.Equal([1], _order.Stops);
        Assert.Equal(["Graz"], Chips(page));
    }

    [Fact]
    public async Task Several_answers_keep_their_chips_in_the_order_picked_whatever_a_search_finds()
    {
        var companies = new Companies(100);
        _order.Stops = [70, 3];
        var page = Render(() => Ui.Combobox.Bind(() => _order.Stops).Items(companies.Source()));

        await Type(page, "05");
        await Pick(page, NameOf(5));

        Assert.Equal([70, 3, 5], _order.Stops);
        Assert.Equal([NameOf(70), NameOf(3), NameOf(5)], Chips(page));
    }

    [Fact]
    public async Task A_chip_no_row_on_offer_draws_is_taken_off_by_its_cross()
    {
        var companies = new Companies(100);
        _order.Stops = [70, 3];
        var page = Render(() => Ui.Combobox.Bind(() => _order.Stops).Items(companies.Source()));
        await Type(page, "05");

        await page.On("[aria-label=\"Remove " + NameOf(70) + "\"]").Click();

        Assert.Equal([3], _order.Stops);
    }

    [Fact]
    public void An_answer_changed_in_code_to_one_with_no_row_says_nothing_of_the_one_before()
    {
        _order.Company = 1;
        var page = Render(() => Ui.Combobox.Bind(() => _order.Company).Items(Towns));
        var before = page.Find(Field).Attribute("value");

        _order.Company = 99;
        page.Render();

        Assert.Equal("Graz", before);
        Assert.Equal("No such company.", page.Find(Field).Attribute("value"));
        Assert.All(page.FindAll("[role=\"option\"]"), static row => Assert.Equal("false", row.Attribute("aria-selected")));
    }

    [Fact]
    public void Rows_stand_in_the_order_they_are_handed_over()
    {
        var page = Render(() => Ui.Combobox.Bind(() => _order.Company).Items(Towns));

        var rows = Rows(page);

        Assert.Equal(["Wien", "Graz", "Linz"], rows);
    }

    [Fact]
    public void A_rows_detail_is_found_by_the_search_and_stands_under_its_words()
    {
        var page = Render(() => Ui.Combobox.Bind(() => _order.Company).Items(Towns));

        var row = page.Find("[data-rask-list-text=\"Graz\"]");

        Assert.Equal("Styria", row.Attribute("data-rask-list-keywords"));
        Assert.Equal("Styria", Assert.Single(page.FindAll(".ui-row-detail"), static line => line.TextContent == "Styria").TextContent);
    }

    [Fact]
    public async Task A_row_from_a_source_is_drawn_as_the_app_draws_it_and_named_by_its_words()
    {
        var companies = new Companies(100);
        var page = Render(() => Ui.Combobox.Bind(() => _order.Company).Items(companies.Source(), c => [Lucide.Check, Markup.Strong[c.Text]]));

        await Pick(page, NameOf(7));

        Assert.Contains("<strong>" + NameOf(7) + "</strong>", page.Html, StringComparison.Ordinal);
        Assert.Equal(7, _order.Company);
        Assert.Equal(NameOf(7), page.Find(Field).Attribute("value"));
    }

    [Fact]
    public void Rows_and_values_held_whole_are_drawn_by_the_app_too()
    {
        var rows = Render(() => Ui.Select.Bind(() => _order.Company).Items(Towns, c => [Markup.Em[c.Text]]));
        var values = Render(() => Ui.Combobox.Bind(() => _order.Lane).Items(["North"], draw: static lane => [Markup.Em[lane]]));

        Assert.Contains("<em>Wien</em>", rows.Html, StringComparison.Ordinal);
        Assert.Contains("<em>North</em>", values.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void Text_that_is_never_null_can_not_be_cleared()
    {
        var bare = new Text();
        var page = Render(() => Ui.Combobox.Bind(() => bare.Align).Items(["left", "right"]));

        Assert.Empty(page.FindAll("[data-slot=\"combobox-clear\"]"));
    }

    [Fact]
    public async Task A_disabled_row_and_a_locked_list_take_no_pick()
    {
        var page = Render(() => Ui.Select.Bind(() => _order.Lane)[Ui.SelectTrigger, Ui.SelectContent[Ui.SelectItem["North"], Ui.SelectItem.Disabled()["South"]]]);
        var locked = Render(() => Ui.Combobox.Bind(() => _order.Lane).Items(["North"]).Disabled());

        await Pick(page, "North");

        Assert.Equal("North", _order.Lane);
        Assert.Null(page.Find("[data-rask-list-text=\"South\"]").Attribute("data-rask-on-click"));
        Assert.NotNull(locked.Find(Field).Attribute("disabled"));
    }

    [Fact]
    public async Task A_refused_submit_marks_the_field_and_a_pick_clears_it()
    {
        var saved = false;
        var page = Render(() => Form.Model(_order).OnSubmit(() => saved = true)[
            Ui.Field[Ui.FieldLabel["Lane"], Ui.Combobox.Bind(() => _order.Lane).Items(["North"]).Validate(static lane => lane is null ? ["Pick one."] : [])],
            Ui.Button.Submit["Save"]]);
        await page.On("form").Submit();
        var refused = page.FindAll("[data-slot=\"field-error\"]").Count;

        await Pick(page, "North");

        Assert.False(saved);
        Assert.Equal(1, refused);
        Assert.Empty(page.FindAll("[data-slot=\"field-error\"]"));
        Assert.Null(page.Find(Field).Attribute("aria-invalid"));
    }

    [Fact]
    public void A_plain_form_posts_the_answer_under_its_members_name()
    {
        (_order.Company, _order.Stops) = (1, [3, 2]);
        var one = Render(() => Ui.Combobox.Bind(() => _order.Company).Items(Towns));
        var several = Render(() => Ui.Combobox.Bind(() => _order.Stops).Items(Towns));
        var named = Render(() => Ui.Select.Name("size").Items(["S", "M"]));
        var locked = Render(() => Ui.Combobox.Bind(() => _order.Company).Items(Towns).Disabled());

        Assert.Equal(["1"], Posted(one, "Company"));
        Assert.Equal(["3", "2"], Posted(several, "Stops"));
        Assert.Equal([""], Posted(named, "size"));
        Assert.Empty(Posted(locked, "Company"));

        static string?[] Posted(Rendered page, string name) => [.. page.FindAll("input[type=\"hidden\"][name=\"" + name + "\"]").Select(static field => field.Attribute("value"))];
    }

    [Fact]
    public void What_a_list_shows_a_pick_by_before_its_answer_is_there_from_the_start()
    {
        var select = Render(() => Ui.Select.Value("M").OnChange(static _ => { }).Items(["S", "M"]));
        var several = Render(() => Ui.Combobox.Bind(() => _order.Stops).Items(Towns));

        Assert.Equal("M", select.Find("[data-slot=\"select-value\"]").Attribute("data-rask-list-words"));
        Assert.Contains("sent", select.Find("[data-rask-list]").Attribute("data-rask-list")!, StringComparison.Ordinal);
        Assert.Contains("data-rask-list-chip", several.Html, StringComparison.Ordinal);
        Assert.Contains("data-rask-list-tick", several.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_lists_on_one_page_may_hold_rows_of_the_same_ids()
    {
        var page = Render(() => Markup.Div[Ui.Combobox.Id("from").Items(Towns), Ui.Combobox.Id("to").Items(Towns)]);

        var ids = page.FindAll("[role=\"option\"]").Select(static row => row.Attribute("id")).ToArray();

        Assert.Equal(6, ids.Distinct(StringComparer.Ordinal).Count());
    }
}
