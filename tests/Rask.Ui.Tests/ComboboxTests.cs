using System.Globalization;
using System.Text.Json;
using Rask.Core.Diagnostics;
using Rask.Testing;
using static UiTests.Companies;

namespace UiTests;

public sealed class Shipment
{
    public int? Company { get; set; }

    public int Supplier { get; set; }

    public List<int> Companies { get; set; } = [];

    public string? Framework { get; set; }
}

/// <summary>The list engine under <c>Ui.Combobox</c>, moved from the kit before this one with what it learnt over long tables.</summary>
public sealed partial class ComboboxTests : ComponentTest
{
    private const string Box = "[data-rask-list-window]";

    private const string Field = "[role=\"combobox\"]";

    private static readonly string[] Frameworks = ["Next.js", "SvelteKit", "Nuxt.js"];

    private readonly Shipment _shipment = new();

    private static string[] Rows(Rendered page) => [.. page.FindAll("[role=\"option\"]").Select(static row => row.Attribute("data-rask-list-text") ?? "")];

    private static Task Scroll(Rendered page, int row) =>
        page.On(Box).Raise("scroll", "{\"target\":{\"scrollTop\":" + (row * 28).ToString(CultureInfo.InvariantCulture) + ",\"clientHeight\":252,\"scrollHeight\":" + (28 * int.Parse(page.FindAll("[role=\"option\"]")[0].Attribute("aria-setsize")!, CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture) + "}}");

    private static Task Type(Rendered page, string text) => page.On(Field).Raise("pause", "{\"value\":" + JsonSerializer.Serialize(text) + "}");

    private static string? Says(Rendered page) => page.Find(Field).Attribute("value");

    [Fact]
    public void A_chosen_row_on_no_page_reached_names_the_field_and_stands_first()
    {
        var companies = new Companies(500);
        _shipment.Company = 450;

        var page = Render(() => Ui.Combobox.Bind(() => _shipment.Company).Items(companies.Source()));

        Assert.Equal(NameOf(450), Says(page));
        Assert.Equal([NameOf(450), NameOf(1)], Rows(page)[..2]);
        Assert.Equal([("", 0, 50, "450")], companies.Asked);
    }

    // Two products of one name: the line under it is all that tells them apart.
    [Fact]
    public void A_rows_detail_stands_under_its_words()
    {
        ChoiceRow<int>[] rows = [new(1, "Diesel", "Sprint"), new(2, "Diesel", "Derby Tour"), new(3, "Petrol")];

        var page = Render(() => Div[Ui.Combobox.Bind(() => _shipment.Company).Items(rows), Ui.Select.Bind(() => _shipment.Supplier).Items(rows)]);

        Assert.Equal(["Sprint", "Derby Tour", "Sprint", "Derby Tour"], page.FindAll(".ui-row-detail").Select(static line => line.TextContent));
        Assert.Equal(["Diesel", "Diesel", "Petrol"], Rows(page)[..3]);
    }

    // Drawn by its place in a long list, each row is as tall as the next: all have the room for the second line.
    [Fact]
    public void The_rows_of_a_long_list_are_as_tall_as_two_lines_once_one_has_a_detail()
    {
        ChoiceRow<int>[] plain = [.. Enumerable.Range(1, 300).Select(static id => new ChoiceRow<int>(id, "Van " + id))];
        ChoiceRow<int>[] told = [.. plain.Select(static row => row.Id == 7 ? row with { Detail = "Oak" } : row)];

        var one = Render(() => Ui.Combobox.Items(plain));
        var two = Render(() => Ui.Combobox.Items(told));

        Assert.Equal(("height:var(--list-row-height)", "28 1 300"), Shape(one));
        Assert.Equal(("height:calc(var(--list-row-height) + 1rem)", "44 1 300"), Shape(two));

        static (string?, string?) Shape(Rendered page) => (page.FindAll("[role=\"option\"]")[0].Attribute("style"), page.Find(Box).Attribute("data-rask-list-window"));
    }

    // The rows of the second list follow what was chosen in the first, or typed anywhere on the page.
    [Fact]
    public void Other_rows_handed_to_it_take_the_place_of_the_ones_before()
    {
        ChoiceRow<int>[] rows = [new(1, "Office"), new(2, "Yard")];
        var page = Render(() => Div[Ui.Combobox.Bind(() => _shipment.Company).Items(rows), Ui.Combobox.Key("free").Items(rows), Ui.Select.Bind(() => _shipment.Supplier).Items(rows)]);

        rows = [new(3, "Depot")];
        page.Render();

        Assert.Equal(["Depot", "Depot", "Depot"], Rows(page));
    }

    [Fact]
    public async Task The_next_page_skips_the_rows_the_list_holds_and_names_none_twice()
    {
        var companies = new Companies(120);
        _shipment.Company = 60;
        var page = Render(() => Ui.Combobox.Bind(() => _shipment.Company).Items(companies.Source()));

        await Scroll(page, 30);
        await Scroll(page, 60);

        Assert.Equal(("", 50, ""), (companies.Asked[1].Typed, companies.Asked[1].Skip, companies.Asked[1].Picked));
        Assert.Contains(NameOf(52), Rows(page));
        Assert.Equal(Rows(page).Length, Rows(page).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task A_far_scroll_asks_for_every_row_up_to_there_in_one_question()
    {
        var companies = new Companies(900);
        var page = Render(() => Ui.Combobox.Bind(() => _shipment.Company).Items(companies.Source()));

        await Scroll(page, 700);

        Assert.Equal(2, companies.Asked.Count);
        Assert.Contains(NameOf(705), Rows(page));
        Assert.Contains("aria-setsize=\"900\"", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_is_typed_is_answered_with_what_it_finds_and_the_field_keeps_its_answer()
    {
        var companies = new Companies(500);
        _shipment.Company = 450;
        var page = Render(() => Ui.Combobox.Bind(() => _shipment.Company).Items(companies.Source()));

        await Type(page, "12");

        Assert.Equal(("12", 0, 50, "450"), companies.Asked[^1]);
        Assert.Equal(NameOf(12), Rows(page)[0]);
        Assert.Equal(NameOf(450), Says(page));
    }

    [Fact]
    public async Task The_answers_own_words_in_the_field_are_no_search()
    {
        var companies = new Companies(500);
        _shipment.Company = 450;
        var page = Render(() => Ui.Combobox.Bind(() => _shipment.Company).Items(companies.Source()));

        await Type(page, NameOf(450));

        Assert.Single(companies.Asked);
    }

    [Fact]
    public async Task An_answer_to_words_typed_over_since_is_dropped()
    {
        var companies = new Companies(500);
        var page = Render(() => Ui.Combobox.Bind(() => _shipment.Company).Items(companies.Source()));
        var slow = companies.Gate = new TaskCompletionSource();
        var first = Type(page, "12");
        companies.Gate = null;

        await Type(page, "34");
        slow.SetResult();
        await first;

        Assert.Equal(NameOf(34), Rows(page)[0]);
    }

    [Fact]
    public void A_source_built_again_each_render_is_not_asked_again_for_nothing()
    {
        var companies = new Companies(500);
        var page = Render(() => Ui.Combobox.Bind(() => _shipment.Company).Items(companies.Source()));

        page.Render();

        Assert.Single(companies.Asked);
    }

    [Fact]
    public async Task A_source_that_asks_something_else_is_asked_again_without_typing()
    {
        var companies = new Companies(20);
        List<int> read = [];
        var page = Render(() => Ui.Combobox.Bind(() => _shipment.Company).Items(companies.Among(read)));

        read.AddRange([3, 5]);
        page.Render();
        await page.Settled();

        Assert.Equal([NameOf(3), NameOf(5)], Rows(page));
        Assert.Equal(2, companies.Asked.Count);
    }

    [Fact]
    public async Task A_search_that_is_another_in_every_render_is_asked_six_times_at_most_and_the_log_names_the_field()
    {
        var companies = new Companies(20);
        List<string> said = [];
        using var capture = RaskDiagnostics.Capture(e =>
        {
            lock (said)
            {
                said.Add(e.Message);
            }
        });

        var page = Render(() => Ui.Combobox.Bind(() => _shipment.Company).Items(companies.AsOf(new object())));
        await page.Settled();

        Assert.InRange(companies.Asked.Count, 1, 6);
        lock (said)
        {
            Assert.All(said, static line => Assert.Contains("_shipment.Company", line, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task A_press_writes_the_rows_id_and_the_field_says_its_name()
    {
        var companies = new Companies(20);
        var page = Render(() => Ui.Combobox.Bind(() => _shipment.Company).Items(companies.Source()));

        await page.On("[data-rask-list-text=\"" + NameOf(7) + "\"]").Click();

        Assert.Equal(7, _shipment.Company);
        Assert.Equal(NameOf(7), Says(page));
    }

    [Fact]
    public void A_chosen_row_that_was_archived_is_still_named()
    {
        var companies = new Companies(20);
        companies.Archived.Add(3);
        _shipment.Company = 3;

        var page = Render(() => Ui.Combobox.Bind(() => _shipment.Company).Items(companies.Source()));

        Assert.Equal(NameOf(3), Says(page));
    }

    [Fact]
    public void A_chosen_id_with_no_row_says_there_is_none_and_is_no_row_of_the_list()
    {
        var companies = new Companies(20);
        _shipment.Company = 999;

        var page = Render(() => Ui.Combobox.Bind(() => _shipment.Company).Items(companies.Source()));

        Assert.Equal("No such company.", Says(page));
        Assert.Equal(NameOf(1), Rows(page)[0]);
    }

    [Fact]
    public async Task What_may_be_left_empty_is_cleared_by_its_button_and_what_may_not_has_none()
    {
        var companies = new Companies(20);
        (_shipment.Company, _shipment.Supplier) = (3, 3);
        var optional = Render(() => Ui.Combobox.Bind(() => _shipment.Company).Items(companies.Source()));
        var needed = Render(() => Ui.Combobox.Bind(() => _shipment.Supplier).Items(companies.Source()));

        await optional.On("[data-slot=\"combobox-clear\"]").Click();

        Assert.Null(_shipment.Company);
        Assert.DoesNotContain("combobox-clear", optional.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("combobox-clear", needed.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_collection_takes_several_answers_each_a_chip()
    {
        var companies = new Companies(500);
        _shipment.Companies = [300, 450];
        var page = Render(() => Ui.Combobox.Bind(() => _shipment.Companies).Items(companies.Source()));

        await page.On("[data-rask-list-text=\"" + NameOf(2) + "\"]").Click();

        Assert.Equal([300, 450, 2], _shipment.Companies);
        Assert.Equal([NameOf(300), NameOf(450), NameOf(2)], page.FindAll("[data-rask-list-chips] > [data-slot=\"combobox-chip\"]").Select(static chip => chip.TextContent.Trim()));
    }

    [Fact]
    public async Task A_chips_cross_takes_that_answer_off()
    {
        var companies = new Companies(20);
        _shipment.Companies = [3, 5];
        var page = Render(() => Ui.Combobox.Bind(() => _shipment.Companies).Items(companies.Source()));

        await page.On("[aria-label=\"Remove " + NameOf(3) + "\"]").Click();

        Assert.Equal([5], _shipment.Companies);
    }

    [Fact]
    public void Rows_that_are_all_here_are_narrowed_by_the_browser()
    {
        var page = Render(() => Ui.Combobox.Bind(() => _shipment.Framework).Items(Frameworks));

        Assert.Equal("filter strict keeps sent", page.Find("[data-rask-list]").Attribute("data-rask-list"));
        Assert.Equal(Frameworks, Rows(page));
        Assert.DoesNotContain("data-rask-on-pause", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_long_list_held_whole_draws_the_rows_its_scroll_shows_and_is_narrowed_here()
    {
        ChoiceRow<int>[] rows = [.. Enumerable.Range(1, 800).Select(static id => new ChoiceRow<int>(id, NameOf(id)))];
        var page = Render(() => Ui.Combobox.Bind(() => _shipment.Company).Items(rows));
        var before = Rows(page).Length;

        await Type(page, "777");

        Assert.InRange(before, 9, 40);
        Assert.Equal([NameOf(777)], Rows(page));
    }

    [Fact]
    public async Task Written_items_are_drawn_as_written_and_found_by_their_words()
    {
        var page = Render(() => Ui.Combobox.Bind(() => _shipment.Company)[
            Ui.ComboboxInput.Placeholder("Pick one"),
            Ui.ComboboxContent[
                Ui.ComboboxEmpty["Nobody."],
                Ui.ComboboxList[
                    Ui.ComboboxItem.Value(1)["Ada"],
                    Ui.ComboboxItem.Value(2).Text("Grace")[Markup.Strong["Grace"], "H."]]]]);

        await page.On("[data-rask-list-text=\"Grace\"]").Click();

        Assert.Equal(2, _shipment.Company);
        Assert.Equal("Grace", Says(page));
        Assert.Contains("<strong>Grace</strong>", page.Html, StringComparison.Ordinal);
        Assert.Contains("Nobody.", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_button_opens_the_list_when_a_trigger_is_written_and_the_input_stands_inside()
    {
        var page = Render(() => Ui.Combobox.Bind(() => _shipment.Framework).Items(Frameworks)[Ui.ComboboxTrigger[Ui.Button.Outline[Ui.ComboboxValue.Placeholder("Choose...")]], Ui.ComboboxContent]);

        Assert.Equal("button", page.Find("[data-slot=\"combobox-trigger\"]").Tag);
        Assert.Contains("Choose...", page.Find("[data-slot=\"combobox-trigger\"]").TextContent, StringComparison.Ordinal);
        Assert.Single(page.FindAll("[data-slot=\"combobox-content\"] [role=\"combobox\"]"));
    }

    [Fact]
    public async Task A_field_hands_its_member_to_the_combobox_written_in_it()
    {
        var companies = new Companies(20);
        var page = Render(() => Ui.Field.Bind(() => _shipment.Company)[Ui.Combobox.Items(companies.Source()).Placeholder("Who")]);

        await page.On("[data-rask-list-text=\"" + NameOf(4) + "\"]").Click();

        Assert.Equal(4, _shipment.Company);
        Assert.Equal("f-company-label", page.Find(Field).Attribute("aria-labelledby"));
        Assert.Equal("Who", page.Find(Field).Attribute("placeholder"));
    }
}
