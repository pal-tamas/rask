using System.ComponentModel.DataAnnotations;
using Rask.Testing;

namespace UiTests;

public enum Plan { [Display(Name = "Free of charge")] Free, Team }

public sealed class Wishes
{
    public Plan Plan { get; set; } = Plan.Team;
    public string Tab { get; set; } = "second";
    public string Side { get; set; } = "top";
    public bool Panel { get; set; }
    public decimal? Amount { get; set; }
}

public sealed partial class PartsTests : ComponentTest
{
    private readonly Wishes _wishes = new();

    [Fact]
    public void A_badge_with_an_address_is_a_link_and_looks_the_same()
    {
        var page = Render(Ui.Badge.Outline.Href("#")["New"]);

        Assert.StartsWith("<a ", page.Html, StringComparison.Ordinal);
        Assert.Contains("ui-badge-variant-outline", page.Html, StringComparison.Ordinal);
        Assert.Contains("href=\"#\"", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_link_to_a_new_tab_tells_it_nothing_of_the_page()
    {
        var page = Render(Ui.Item.Href("https://example.com").Target("_blank")["Out"]);

        Assert.Contains("target=\"_blank\" rel=\"noopener noreferrer\"", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void An_icon_is_spaced_by_the_side_it_stands_on()
    {
        var page = Render(Ui.Badge[Lucide.Check, "Paid"]);

        Assert.Contains("data-icon=\"inline-start\"", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_step_wins_over_the_tag_of_its_name()
    {
        var button = Render(Ui.Button.Link["More"]);
        var legend = Render(Ui.FieldLegend.Label["Colour"]);

        Assert.Contains("ui-button-variant-link", button.Html, StringComparison.Ordinal);
        Assert.Equal("label", legend.Find("legend").Attribute("data-variant"));
    }

    [Fact]
    public void Data_and_names_are_a_first_step_as_pairs_on_a_control()
    {
        var page = Render(Ui.Input.Data(("row", "7"), ("bare", null)).Aria("label", "Name"));

        Assert.Equal("7", page.Find("input").Attribute("data-row"));
        Assert.Equal("Name", page.Find("input").Attribute("aria-label"));
        Assert.Contains(" data-bare ", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_separator_in_a_breadcrumb_draws_its_arrow_unless_another_is_written()
    {
        var plain = Render(Ui.BreadcrumbSeparator);
        var written = Render(Ui.BreadcrumbSeparator["/"]);

        Assert.Contains("lucide-chevron-right", plain.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("lucide", written.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void The_first_tab_that_can_be_pressed_is_shown_when_none_is_named()
    {
        var page = Render(Ui.Tabs[
            Ui.TabsList[Ui.TabsTrigger.Value("a").Disabled()["A"], Ui.TabsTrigger.Value("b")["B"]],
            Ui.TabsContent.Value("a")["first"],
            Ui.TabsContent.Value("b")["second"]]);

        Assert.Equal("true", page.Find("[data-rask-tab=\"b\"]").Attribute("aria-selected"));
        Assert.Equal("false", page.Find("[data-rask-tab=\"a\"]").Attribute("aria-selected"));
        Assert.True(page.FindAll("[role=\"tabpanel\"]")[0].Attributes.ContainsKey("hidden"));
        Assert.False(page.FindAll("[role=\"tabpanel\"]")[1].Attributes.ContainsKey("hidden"));
    }

    [Fact]
    public void A_bound_row_of_tabs_shows_the_members_tab_and_each_names_the_other()
    {
        var page = Render(Ui.Tabs.Bind(() => _wishes.Tab)[
            Ui.TabsList[Ui.TabsTrigger.Value("first")["A"], Ui.TabsTrigger.Value("second")["B"]],
            Ui.TabsContent.Value("first")["1"],
            Ui.TabsContent.Value("second")["2"]]);

        var tab = page.Find("[data-rask-tab=\"second\"]");
        var panel = page.FindAll("[role=\"tabpanel\"]")[1];

        Assert.Equal("true", tab.Attribute("aria-selected"));
        Assert.Equal(panel.Attribute("id"), tab.Attribute("aria-controls"));
        Assert.Equal(tab.Attribute("id"), panel.Attribute("aria-labelledby"));
        Assert.Single(page.FindAll("input[type=\"hidden\"]"));
    }

    [Fact]
    public void Who_listens_to_a_bound_row_of_tabs_hears_of_the_choice_at_once()
    {
        var plain = Render(Ui.Tabs.Bind(() => _wishes.Tab)[Ui.TabsList[Ui.TabsTrigger.Value("first")["A"]]]);
        var heard = Render(Ui.Tabs.Bind(() => _wishes.Tab).OnChange(static _ => { })[Ui.TabsList[Ui.TabsTrigger.Value("first")["A"]]]);

        // With the reader's next action, unless somebody waits for it.
        Assert.Equal("action", plain.Find("input[type=\"hidden\"]").Attribute("data-rask-bind-on"));
        Assert.NotEqual("action", heard.Find("input[type=\"hidden\"]").Attribute("data-rask-bind-on"));
    }

    [Fact]
    public void An_accordion_opens_one_item_at_a_time_unless_it_is_told_otherwise()
    {
        var one = Render(Ui.Accordion.Value("a")[Ui.AccordionItem.Value("a")[Ui.AccordionTrigger["A"], Ui.AccordionContent["1"]], Ui.AccordionItem.Value("b")[Ui.AccordionTrigger["B"], Ui.AccordionContent["2"]]]);
        var several = Render(Ui.Accordion.Multiple().Value("a", "b")[Ui.AccordionItem.Value("a")[Ui.AccordionTrigger["A"]], Ui.AccordionItem.Value("b")[Ui.AccordionTrigger["B"]]]);

        Assert.Single(one.FindAll("details[open]"));
        Assert.Single(one.FindAll("details").Select(d => d.Attribute("name")).Distinct());
        Assert.All(several.FindAll("details"), d => Assert.False(d.Attributes.ContainsKey("name")));
        Assert.Equal(2, several.FindAll("details[open]").Count);
    }

    [Fact]
    public void A_heading_of_an_accordion_draws_its_chevrons_beside_its_words()
    {
        var page = Render(Ui.AccordionTrigger["Shipping"]);

        Assert.Equal(2, page.FindAll("svg").Count);
        Assert.Contains("Shipping<svg", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_trigger_is_the_element_written_inside_it()
    {
        var page = Render(Ui.DropdownMenu[Ui.DropdownMenuTrigger[Button.Class("plain")["More"]], Ui.DropdownMenuContent["rows"]]);

        Assert.Single(page.FindAll("button"));
        Assert.Equal(page.Find("[role=\"menu\"]").Id, page.Find("button").Attribute("popovertarget"));
    }

    [Fact]
    public async Task A_collapsible_writes_the_member_it_is_bound_to()
    {
        var page = Render(Ui.Collapsible.Bind(() => _wishes.Panel)[Ui.CollapsibleTrigger["More"], Ui.CollapsibleContent["Rest"]]);

        await page.On("input[type=\"hidden\"]").Change("open");

        Assert.True(_wishes.Panel);
        Assert.Equal("true", page.Find("button").Attribute("aria-expanded"));
    }

    [Fact]
    public void A_collapsible_nobody_listens_to_tells_the_page_nothing()
    {
        var page = Render(Ui.Collapsible.Open()[Ui.CollapsibleTrigger["More"], Ui.CollapsibleContent["Rest"]]);

        Assert.Equal("0 open", page.Find("[data-slot=\"collapsible\"]").Attribute("data-rask-disclosure"));
        Assert.Equal(page.Find("[data-slot=\"collapsible-content\"]").Id, page.Find("button").Attribute("aria-controls"));
        Assert.DoesNotContain("data-rask-on-", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_radio_group_over_an_enum_offers_its_values_by_their_names()
    {
        var page = Render(Ui.Field.Bind(() => _wishes.Plan)[Ui.RadioGroup]);

        Assert.Equal(2, page.FindAll("input[type=\"radio\"]").Count);
        Assert.Contains("Free of charge", page.Html, StringComparison.Ordinal);
        Assert.Equal("Team", page.Find("input[checked]").Attribute("value"));
        Assert.Single(page.FindAll("input").Select(i => i.Attribute("name")).Distinct());
    }

    [Fact]
    public async Task Choosing_a_radio_writes_the_member()
    {
        var page = Render(Ui.RadioGroup.Bind(() => _wishes.Plan)[Ui.RadioGroupItem.Value(Plan.Free).Id("free"), Ui.RadioGroupItem.Value(Plan.Team).Id("team")]);

        await page.On("#free").Change("Free");

        Assert.Equal(Plan.Free, _wishes.Plan);
    }

    [Fact]
    public void A_native_select_marks_the_members_option_among_the_ones_written()
    {
        _wishes.Side = "bottom";

        var page = Render(Ui.NativeSelect.Bind(() => _wishes.Side)[
            Ui.NativeSelectOption.Value("top")["Top"],
            Ui.NativeSelectOptGroup.Label("Others")[Ui.NativeSelectOption.Value("bottom")["Bottom"]]]);

        Assert.Equal("Bottom", page.Find("option[selected]").TextContent);
        Assert.NotNull(page.Find("optgroup[label=\"Others\"]"));
    }

    [Fact]
    public void A_progress_says_how_much_is_done_and_what_names_it()
    {
        var page = Render(Ui.Progress.Value(1).Max(4)[Ui.ProgressLabel["Upload"], Ui.ProgressValue]);

        var bar = page.Find("[role=\"progressbar\"]");

        Assert.Equal("1", bar.Attribute("aria-valuenow"));
        Assert.Equal("4", bar.Attribute("aria-valuemax"));
        Assert.Equal(page.Find("[data-slot=\"progress-label\"]").Attribute("id"), bar.Attribute("aria-labelledby"));
        Assert.Contains("width:25%", page.Html, StringComparison.Ordinal);
        Assert.Contains("25", page.Find("[data-slot=\"progress-value\"]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_progress_nobody_can_measure_says_no_number()
    {
        var page = Render(Ui.Progress);

        Assert.False(page.Find("[role=\"progressbar\"]").Attributes.ContainsKey("aria-valuenow"));
    }

    [Fact]
    public void A_tooltip_describes_what_it_is_written_for()
    {
        var page = Render(Ui.Tooltip[Ui.TooltipTrigger[Ui.Button.Outline["Save"]], Ui.TooltipContent["Keeps it"]]);

        var (words, button) = (page.Find("[role=\"tooltip\"]").Attribute("id"), page.Find("button"));

        Assert.Equal(words, button.Attribute("aria-describedby"));
        Assert.Equal(words, button.Attribute("data-rask-tooltip"));
        // Nothing stands around the button: a group of buttons lays out its own children.
        Assert.StartsWith("<button ", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_menus_ticked_row_writes_its_member_and_keeps_the_menu_open()
    {
        var page = Render(Ui.DropdownMenu[Ui.DropdownMenuTrigger["Open"], Ui.DropdownMenuContent[Ui.DropdownMenuCheckboxItem.Bind(() => _wishes.Panel)["Panel"]]]);

        await page.On("[role=\"menuitemcheckbox\"]").Click();

        Assert.True(_wishes.Panel);
        Assert.True(page.Find("[role=\"menuitemcheckbox\"]").Attributes.ContainsKey("data-rask-keep-open"));
    }

    [Fact]
    public async Task A_menus_chosen_row_writes_the_groups_member()
    {
        var page = Render(Ui.DropdownMenu[Ui.DropdownMenuTrigger["Open"], Ui.DropdownMenuContent[
            Ui.DropdownMenuRadioGroup.Bind(() => _wishes.Side)[Ui.DropdownMenuRadioItem.Value("top")["Top"], Ui.DropdownMenuRadioItem.Value("left").Data("row", "left")["Left"]]]]);

        await page.On("[data-row=\"left\"]").Click();

        Assert.Equal("left", _wishes.Side);
    }

    [Fact]
    public void A_groups_input_binds_and_is_drawn_as_the_groups()
    {
        var page = Render(Ui.Field.Bind(() => _wishes.Amount)[Ui.InputGroupInput.Placeholder("0")]);

        Assert.Equal("input-group-control", page.Find("input").Attribute("data-slot"));
        Assert.Contains("ui-input-group-input", page.Html, StringComparison.Ordinal);
        Assert.Equal("0", page.Find("input").Attribute("placeholder"));
    }

    [Fact]
    public async Task A_menubars_menus_are_the_dropdowns_with_a_word_for_a_button()
    {
        var page = Render(() => Ui.Menubar[
            Ui.MenubarMenu[
                Ui.MenubarTrigger["View"],
                Ui.MenubarContent[Ui.MenubarCheckboxItem.Bind(() => _wishes.Panel)["Panel"], Ui.MenubarItem.Disabled()["Reload"]]]]);

        await page.On("[role=\"menuitemcheckbox\"]").Click();

        Assert.True(_wishes.Panel);
        Assert.Equal(page.Find("[role=\"menu\"]").Attribute("id"), page.Find("button").Attribute("popovertarget"));
        Assert.Equal("menuitem", page.Find("[role=\"menubar\"] > button").Attribute("role"));
        Assert.Equal("bottom start 8 -4", page.Find("[role=\"menu\"]").Attribute("data-rask-place"));
    }

    [Fact]
    public void A_context_menu_opens_where_its_area_is_pressed()
    {
        var page = Render(Ui.ContextMenu[Ui.ContextMenuTrigger["Here"], Ui.ContextMenuContent[Ui.ContextMenuItem.Destructive["Delete"]]]);

        Assert.Equal(page.Find("[role=\"menu\"]").Attribute("id"), page.Find("[data-slot=\"context-menu-trigger\"]").Attribute("data-rask-contextmenu"));
        Assert.Equal("destructive", page.Find("[role=\"menuitem\"]").Attribute("data-variant"));
    }

    [Fact]
    public void A_hover_card_waits_as_long_as_its_trigger_says()
    {
        var plain = Render(Ui.HoverCard[Ui.HoverCardTrigger["Rask"], Ui.HoverCardContent["A framework."]]);
        var quick = Render(Ui.HoverCard[Ui.HoverCardTrigger.Delay(10).CloseDelay(100)[Ui.Button.Href("#")["Rask"]], Ui.HoverCardContent["A framework."]]);

        Assert.Equal("600 300", plain.Find("[data-slot=\"hover-card\"]").Attribute("data-rask-hover-delay"));
        Assert.Equal("0", plain.Find("[data-slot=\"hover-card-trigger\"]").Attribute("tabindex"));
        Assert.Equal("10 100", quick.Find("[data-slot=\"hover-card\"]").Attribute("data-rask-hover-delay"));
        Assert.Equal("a", quick.Find("[data-slot=\"hover-card-trigger\"]").Tag);
    }

    [Fact]
    public async Task A_page_is_turned_where_it_stands_or_by_an_address_and_one_with_neither_can_not_be()
    {
        var at = 1;
        var page = Render(() => Ui.Pagination[Ui.PaginationPrevious, Ui.PaginationLink.IsActive().OnClick(() => at = 2)["2"], Ui.PaginationLink.Href("/3")["3"]]);

        await page.On("button[data-active=\"true\"]").Click();

        Assert.Equal(2, at);
        Assert.NotNull(page.FindAll("button")[0].Attribute("disabled"));
        Assert.Equal("page", page.Find("[data-active=\"true\"]").Attribute("aria-current"));
        Assert.Null(page.Find("a").Attribute("aria-current"));
    }

    [Fact]
    public void An_icon_in_a_drawing_stands_where_it_is_told_and_a_plain_one_is_as_it_was()
    {
        var dot = Render(Lucide.Check.X(1.5).Y(-4).Width(20).Height(20).Fill("white").Stroke("red")).Find("svg");
        var plain = Render(Lucide.Check).Find("svg");

        Assert.Equal(["1.5", "-4", "20", "20", "white", "red"], new[] { "x", "y", "width", "height", "fill", "stroke" }.Select(dot.Attribute));
        Assert.Equal([null, null, "24", "24", "none", "currentColor"], new[] { "x", "y", "width", "height", "fill", "stroke" }.Select(plain.Attribute));
    }
}
