using System.Globalization;
using Rask.Core;
using Rask.OldTests.Flux;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

using static Rask.Markup;

/// <summary>
///     Which handlers of a kit control say they only draw it (<c>data-rask-draws</c>): the runtime sends those
///     alone, and nothing that waits for the reader's next action is written for them. A handler that reaches
///     a callback the app gave, or writes a value now, is never named.
/// </summary>
public partial class UiDrawsTests
{
    private const string Mark = "data-rask-draws";

    private static readonly DateOnly Today = new(2026, 1, 15);

    private static readonly string[] Words = ["Alpha", "Beta"];

    private static IEnumerable<Component> Options() => Words.Select(word => Ui.SelectOption.Key(word).Value(word)[word]);

    private static string? Draws(Rendered page, string selector) => page.FindAll(selector)[0].Attribute(Mark);

    private static string Day(int day) =>
        "button[aria-label=\"" + new DateOnly(2026, 1, day).ToString("D", CultureInfo.GetCultureInfo("en-US")) + "\"]";

    // The list itself is the browser's (`data-rask-list`, rask-hooks/list.ts): opening it, its cursor, its keys and
    // its search have no handler to name. A pick that waits is the browser's too (rask-hooks/lib/list-held.ts): the one
    // field it is written into waits for the next action, and nothing is drawn by the page.
    [Fact]
    public void A_listbox_that_waits_holds_a_pick_in_the_browser_and_hears_nothing_of_its_list()
    {
        var a = new Answers();

        var page = Rendered.Render(() => Ui.Select.Bind(() => a.One).Listbox.Searchable()[Options()]);

        Assert.Null(page.FindAll("[data-ui-option]")[0].Attribute("data-rask-on-click"));
        Assert.Equal("Alpha", page.FindAll("[data-ui-option]")[0].Attribute("data-rask-list-value"));
        Assert.Equal("action", page.Find("[data-ui-select] > input[type=\"hidden\"]").Attribute("data-rask-bind-on"));
        Assert.Empty(page.FindAll("[" + Mark + "]"));
        Assert.Null(page.Find("[popover]").Attribute("data-rask-on-toggle"));
        Assert.Null(page.FindAll("[data-ui-option]")[0].Attribute("data-rask-on-mouseenter"));
        Assert.Null(page.Find("[data-ui-select-search] input").Attribute("data-rask-on-input"));
        Assert.Null(page.Find("[data-ui-select-search] button").Attribute("data-rask-on-click"));
        Assert.Null(page.Find("[data-ui-select-button]").Attribute("data-rask-on-keydown"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_pick_that_is_written_or_told_at_once_is_an_action(bool bound)
    {
        var a = new Answers();

        var page = Rendered.Render(() => bound
            ? Ui.Select.Bind(() => a.One).Live().Listbox.Searchable()[Options()]
            : Ui.Select.Value(a.One).OnChange(one => a.One = one).Listbox.Searchable()[Options()]);

        Assert.NotNull(page.FindAll("[data-ui-option]")[0].Attribute("data-rask-on-click"));
        Assert.Null(Draws(page, "[data-ui-option]"));
        Assert.Empty(page.FindAll("[" + Mark + "]"));
    }

    [Fact]
    public void A_search_the_page_listens_to_is_an_action_at_every_key_and_its_clear_button_is_the_browsers()
    {
        var a = new Answers();

        var page = Rendered.Render(() => Ui.Select.Bind(() => a.One).Listbox.Searchable()[Ui.SelectSearch.OnInput(_ => { }), Options()]);

        Assert.NotNull(page.Find("[data-ui-select-search] input").Attribute("data-rask-on-input"));
        Assert.Null(Draws(page, "[data-ui-select-search] input"));
        Assert.NotNull(page.Find("[data-ui-select-search] button").Attribute("data-rask-clear"));
        Assert.Null(page.Find("[data-ui-select-search] button").Attribute("data-rask-on-click"));
    }

    [Fact]
    public void A_row_that_creates_is_an_action_and_the_text_it_is_about_goes_ahead_of_its_press()
    {
        var a = new Answers();

        var page = Rendered.Render(() => Ui.Select.Bind(() => a.One).Listbox.Searchable()[Options(), Ui.SelectOptionCreate.OnClick(_ => { })["Create"]]);

        Assert.NotNull(page.Find("[data-ui-option-create]").Attribute("data-rask-on-click"));
        Assert.Null(Draws(page, "[data-ui-option-create]"));
        Assert.Equal("action", page.Find("[data-ui-select-search] input").Attribute("data-rask-bind-on"));
        Assert.Null(Draws(page, "[data-ui-select-search] input"));
    }

    [Fact]
    public void A_combobox_and_a_pillbox_that_wait_hold_their_picks_pills_and_clear_in_the_browser()
    {
        var a = new Answers { Picked = "Alpha", Many = ["Alpha"] };

        var page = Rendered.Render(() => Fragment[
            Div.Id("combo")[Ui.Select.Bind(() => a.Picked).Combobox.Clearable()[Options()]],
            Div.Id("pills")[Ui.Pillbox.Bind(() => a.Many).Combobox[Words.Select(word => Ui.PillboxOption.Key(word)[word])]]
        ]);

        Assert.Null(page.FindAll("#combo [data-ui-option]")[0].Attribute("data-rask-on-click"));
        Assert.Null(page.Find("#combo button[aria-label=\"Clear selected\"]").Attribute("data-rask-on-click"));
        Assert.NotNull(page.Find("#combo button[aria-label=\"Clear selected\"]").Attribute("data-rask-list-clear"));
        Assert.Empty(page.FindAll("#combo [" + Mark + "]"));
        Assert.Null(Draws(page, "#combo input[role=\"combobox\"]"));
        Assert.Null(page.Find("#pills [data-ui-pillbox-trigger] [data-value=\"Alpha\"] [data-rask-list-remove]").Attribute("data-rask-on-click"));
        Assert.Empty(page.FindAll("#pills [data-ui-listbox-option][data-rask-on-click]"));
        Assert.Empty(page.FindAll("#pills [" + Mark + "]"));
        Assert.Null(Draws(page, "#pills input"));
    }

    [Fact]
    public void A_calendar_draws_in_the_browser_and_sends_nothing_that_only_draws()
    {
        var a = new Answers();

        var page = Rendered.Render(() => Ui.Calendar.Bind(() => a.Day).SelectableHeader().WithToday().Locale("en-US").On(Today));

        Assert.DoesNotContain("data-rask-draws", page.Html, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(page.Html, "data-rask-on-"));
    }

    [Fact]
    public void A_panel_nobody_listens_to_sends_nothing_at_all_and_one_the_page_hears_is_an_action()
    {
        var silent = Rendered.Render(() => Ui.Dropdown[Ui.Button["Open"], Ui.Menu[Ui.MenuItem["One"]]]);
        var heard = Rendered.Render(() => Ui.Dropdown.OnToggle(_ => { })[Ui.Button["Open"], Ui.Menu[Ui.MenuItem["One"]]]);

        Assert.Null(silent.Find("[role=\"menu\"]").Attribute("data-rask-on-toggle"));
        Assert.NotNull(heard.Find("[role=\"menu\"]").Attribute("data-rask-on-toggle"));
        Assert.Null(Draws(heard, "[role=\"menu\"]"));
        Assert.Null(Draws(silent, "[role=\"menu\"]"));
    }

    [Fact]
    public void A_tab_is_switched_in_the_browser_so_no_tab_hears_a_press_to_mark_and_a_heard_row_is_an_action()
    {
        // Selecting is the runtime's (rask-tabs.ts): nothing is sent for it, so there is no event to call drawing.
        var silent = Rendered.Render(() => Ui.Tabs[Ui.Tab.Name("a")["A"], Ui.Tab.Name("b")["B"]]);
        var heard = Rendered.Render(() => Ui.Tabs.OnChange(_ => { })[Ui.Tab.Name("a")["A"], Ui.Tab.Name("b")["B"]]);

        Assert.DoesNotContain("data-rask-on-", silent.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-rask-draws", silent.Html, StringComparison.Ordinal);
        Assert.NotNull(heard.Find("[role=\"tablist\"] > input").Attribute("data-rask-on-change"));
        Assert.Null(Draws(heard, "[role=\"tablist\"] > input"));
    }

    [Fact]
    public void A_group_of_boxes_that_waits_draws_each_tick_and_a_box_the_page_holds_does_not()
    {
        var a = new Answers();

        var page = Rendered.Render(() => Fragment[
            Div.Id("group")[Ui.CheckboxGroup.Bind(() => a.Many)[Words.Select(word => Ui.Checkbox.Key(word).Value(word).Label(word))]],
            Div.Id("alone")[Ui.Checkbox.Checked(false).OnChange(_ => { }).Label("Alone")]
        ]);

        Assert.Equal("change", Draws(page, "#group input"));
        Assert.Null(Draws(page, "#alone input"));
    }

    private sealed class Answers
    {
        public string? One { get; set; }

        public string? Picked { get; set; }

        public List<string> Many { get; set; } = [];

        public DateOnly Day { get; set; }
    }
}
