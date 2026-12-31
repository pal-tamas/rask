using System.Globalization;
using System.Text.Json;
using Rask.Testing;

namespace UiTests;

/// <summary>A long list held whole: the rows its scroll shows, and what the browser can't do without the rest: narrowing and type-ahead.</summary>
public sealed partial class ListWindowTests : ComponentTest
{
    private const string Box = "[data-rask-list-window]";

    private const string Seek = "[data-rask-list-seek]";

    private const int Row = 28;

    private int? _picked;

    private List<int> _several = [];

    private static string NameOf(int id) => id == 900 ? "Zeppelin" : "Parcel " + id.ToString("0000", CultureInfo.InvariantCulture);

    private static ChoiceRow<int>[] Parcels(int count, Func<int, string?>? detail = null) =>
        [.. Enumerable.Range(0, count).Select(id => new ChoiceRow<int>(id, NameOf(id), detail?.Invoke(id)))];

    private Rendered Select(int count) => Render(() => Ui.Select.Value(_picked).OnChange(value => _picked = value).Items(Parcels(count)));

    private Rendered Combobox(int count) => Render(() => Ui.Combobox.Value(_picked).OnChange(value => _picked = value).Items(Parcels(count)));

    private static string[] Rows(Rendered page) => [.. page.FindAll("[role=\"option\"]").Select(static row => row.Attribute("data-rask-list-text")!)];

    private static int[] Places(Rendered page) => [.. page.FindAll("[role=\"option\"]").Select(static row => int.Parse(row.Attribute("aria-posinset")!, CultureInfo.InvariantCulture))];

    private static int[] Unseen(Rendered page) =>
        [.. page.FindAll(".ui-list-unseen").Select(static room => Row * int.Parse(room.Attribute("style")!["height:calc(".Length..].Split(' ')[0], CultureInfo.InvariantCulture))];

    private static Task Scroll(Rendered page, int row) =>
        page.On(Box).Raise("scroll", "{\"target\":{\"scrollTop\":" + (row * Row).ToString(CultureInfo.InvariantCulture) + ",\"clientHeight\":252,\"scrollHeight\":" + (All(page) * Row).ToString(CultureInfo.InvariantCulture) + "}}");

    private static int All(Rendered page) => int.Parse(page.FindAll("[role=\"option\"]")[0].Attribute("aria-setsize")!, CultureInfo.InvariantCulture);

    private static Task Type(Rendered page, string text) => page.On("input[role=\"combobox\"]").Raise("pause", "{\"value\":" + JsonSerializer.Serialize(text) + "}");

    [Fact]
    public void A_hundred_rows_are_drawn_whole_and_cut_no_words()
    {
        var page = Select(99);

        var rows = page.FindAll("[role=\"option\"]");

        Assert.Equal(100, rows.Count); // and the one that chooses nothing
        Assert.Empty(page.FindAll(Box));
        Assert.Empty(page.FindAll(Seek));
        Assert.All(rows, static row => Assert.Null(row.Attribute("style")));
        Assert.All(rows, static row => Assert.Null(row.Attribute("title")));
    }

    [Fact]
    public void A_thousand_rows_are_as_tall_as_all_of_them_and_draw_the_ones_the_box_shows()
    {
        var page = Combobox(1000);

        var drawn = Rows(page).Length;

        Assert.InRange(drawn, 9, 30);
        Assert.Equal("Parcel 0000", Rows(page)[0]);
        Assert.Equal([0, (1000 - drawn) * Row], Unseen(page));
        Assert.All(page.FindAll("[role=\"option\"]"), static row => Assert.Equal("1000", row.Attribute("aria-setsize")));
        Assert.All(page.FindAll("[role=\"option\"]"), static row => Assert.Equal("height:var(--list-row-height)", row.Attribute("style")));
        Assert.Equal(Enumerable.Range(1, drawn), Places(page));
    }

    [Fact]
    public async Task A_scroll_draws_the_rows_there_and_the_last_one_can_be_picked()
    {
        var page = Combobox(1000);

        await Scroll(page, 500);
        var middle = Places(page);
        await Scroll(page, 991);
        await page.On("[aria-posinset=\"1000\"]").Click();

        Assert.Contains(501, middle);
        Assert.DoesNotContain(1, middle);
        Assert.Equal(999, _picked);
        Assert.Equal("Parcel 0999", page.Find("input[role=\"combobox\"]").Attribute("value"));
    }

    [Fact]
    public async Task What_is_typed_narrows_the_whole_list_and_starts_it_at_the_top()
    {
        var page = Combobox(1000);
        await Scroll(page, 600);
        var before = page.Find(Box).Attribute("data-rask-list-window")!.Split(' ');

        await Type(page, "PARCEL 09");
        var after = page.Find(Box).Attribute("data-rask-list-window")!.Split(' ');

        Assert.Equal("Parcel 0901", Rows(page)[0]);
        Assert.Equal("99", after[2]);
        Assert.NotEqual(before[1], after[1]);
    }

    [Fact]
    public async Task A_search_that_finds_nothing_says_so_and_an_emptied_one_shows_all_again()
    {
        var page = Combobox(1000);

        await Type(page, "nothing like it");
        var none = Rows(page);
        var said = page.Find("[data-slot=\"combobox-empty\"]").Attribute("data-hidden");
        await Type(page, "");

        Assert.Empty(none);
        Assert.Null(said);
        Assert.Equal("Parcel 0000", Rows(page)[0]);
    }

    [Fact]
    public void The_browser_neither_hides_the_rows_of_a_windowed_list_nor_waits_at_every_key()
    {
        var page = Combobox(1000);

        var field = page.Find("input[role=\"combobox\"]");

        Assert.DoesNotContain("filter", page.Find("[data-rask-list]").Attribute("data-rask-list")!, StringComparison.Ordinal);
        Assert.Equal("100", field.Attribute("data-rask-debounce"));
        Assert.Null(field.Attribute("data-rask-on-input"));
    }

    [Fact]
    public async Task Letters_in_an_open_select_find_a_row_that_is_not_drawn()
    {
        var page = Select(1000);

        await page.On(Seek).Input("7\n1\n-1\nz\nz");

        Assert.Equal("7 901", page.Find(Box).Attribute("data-rask-list-sought")); // the first row chooses nothing
        Assert.Contains("Zeppelin", Rows(page));
        Assert.Null(_picked);
    }

    [Fact]
    public async Task Letters_on_a_shut_select_pick_the_row_they_land_on()
    {
        var page = Select(1000);

        await page.On(Seek).Input("0\n0\n-1\nze\ne");

        Assert.Equal(900, _picked);
        Assert.Equal("Zeppelin", page.TextOf("[data-slot=\"select-value\"]"));
    }

    [Fact]
    public async Task Letters_that_are_not_the_browsers_own_say_nothing()
    {
        var page = Select(1000);

        await page.On(Seek).Input("nonsense");
        await page.On(Seek).Input("7\n1\n-1\n" + new string('z', 65) + "\nz");

        Assert.Null(page.Find(Box).Attribute("data-rask-list-sought"));
        Assert.Null(_picked);
    }

    [Fact]
    public async Task The_chosen_row_says_where_it_is_and_is_named_once_it_is_scrolled_away()
    {
        _picked = 700;
        var page = Combobox(1000);

        await Scroll(page, 0);

        Assert.Equal("700", page.Find(Box).Attribute("data-rask-list-picked"));
        Assert.DoesNotContain("Parcel 0700", Rows(page));
        Assert.Equal("Parcel 0700", page.Find("input[role=\"combobox\"]").Attribute("value"));
    }

    [Fact]
    public void A_list_of_several_answers_is_windowed_too()
    {
        var page = Render(() => Ui.Combobox.Value(_several).OnChange(values => _several = values).Items(Parcels(1000)));

        var rows = page.FindAll("[role=\"option\"]");

        Assert.InRange(rows.Count, 9, 30);
        Assert.Equal("true", page.Find("[role=\"listbox\"]").Attribute("aria-multiselectable"));
    }

    [Fact]
    public async Task The_answers_own_words_narrow_nothing()
    {
        _picked = 3;
        var page = Combobox(1000);

        await Type(page, "Parcel 0003");
        var all = page.Find(Box).Attribute("data-rask-list-window")!.Split(' ')[2];
        await Type(page, "eppel");

        Assert.Equal("1000", all);
        Assert.Equal(["Zeppelin"], Rows(page));
    }

    [Fact]
    public void A_windowed_row_stays_one_line_and_says_the_words_it_cuts_in_its_title()
    {
        var page = Render(() => Ui.Combobox.Value(_picked).OnChange(value => _picked = value).Items(Parcels(1000, static id => id == 0 ? "On its way" : null)));

        var (first, second) = (page.Find("[aria-posinset=\"1\"]"), page.Find("[aria-posinset=\"2\"]"));

        Assert.Equal("Parcel 0000\nOn its way", first.Attribute("title"));
        Assert.Equal("Parcel 0001", second.Attribute("title"));
        Assert.Equal(first.Attribute("style"), second.Attribute("style"));
    }

    [Fact]
    public async Task A_look_with_taller_rows_is_windowed_by_what_the_browser_says_they_are()
    {
        var page = Combobox(1000);
        var all = All(page);

        await page.On(Box).Raise("scroll", "{\"target\":{\"scrollTop\":" + (32 * 60).ToString(CultureInfo.InvariantCulture) + ",\"clientHeight\":252,\"scrollHeight\":" + ((32 * all) + 8).ToString(CultureInfo.InvariantCulture) + "}}");

        Assert.Equal("51", page.FindAll("[role=\"option\"]")[0].Attribute("aria-posinset"));
        Assert.StartsWith("32 ", page.Find(Box).Attribute("data-rask-list-window"), StringComparison.Ordinal);
    }
}
