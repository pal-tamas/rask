using System.Text.RegularExpressions;

namespace Rask.UiTests.Components;

using static Rask.UiTests.Markup;

/// <summary>
///     What a dropdown and each kind of menu row writes:
///     <c>Ui.Dropdown[trigger, Ui.Menu[Ui.MenuItem…]]</c>, Flux UI's <c>flux:dropdown</c> and <c>flux:menu</c>.
/// </summary>
/// <remarks>
///     The markup contract: the roles and ARIA a screen reader hears, the attributes the browser and the runtime
///     act on, and the <c>data-ui-*</c> markers the stylesheet and the parity tool key on. How it LOOKS is held to
///     Flux by <c>flux parity</c> and <c>flux parity-menu</c>; what the keys do, by
///     <see cref="UiDropdownInteractionTests" />.
/// </remarks>
public partial class UiDropdownTests
{
    private static string Html(global::Rask.Core.Component menu) => Ui.Dropdown[Button["Options"], menu].ToHtml().AsText();

    private static string Row(string html, string words) =>
        Regex.Match(html, "<(button|a)\\b[^>]*>(?:(?!</\\1>).)*?" + Regex.Escape(words) + ".*?</\\1>", RegexOptions.Singleline).Value;

    [Fact]
    public void The_first_child_becomes_the_button_that_opens_the_menu()
    {
        var html = Ui.Dropdown[Button.Class("mine").Aria("label", "More")["Options"], Ui.Menu[Ui.MenuItem["Edit"]]].ToHtml().AsText();

        var trigger = Regex.Match(html, "<button[^>]*>Options").Value;
        var panel = Regex.Match(trigger, "popovertarget=\"([^\"]+)\"").Groups[1].Value;

        Assert.Matches("<div[^>]*data-ui-dropdown=\"\"", html);
        // Flux's own value, whatever the trigger opens.
        Assert.Contains("aria-haspopup=\"true\"", trigger, StringComparison.Ordinal);
        Assert.Contains("aria-expanded=\"false\"", trigger, StringComparison.Ordinal);
        Assert.Contains("aria-controls=\"" + panel + "\"", trigger, StringComparison.Ordinal);
        // It is the caller's element: what they put on it is still there.
        Assert.Contains("class=\"mine\"", trigger, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"More\"", trigger, StringComparison.Ordinal);
        Assert.Matches("<div id=\"" + Regex.Escape(panel) + "\"[^>]*popover=\"auto\"", html);
    }

    [Fact]
    public void A_trigger_with_a_tooltip_still_opens_the_menu_from_its_own_button()
    {
        var html = Ui.Dropdown[Ui.Button.Tooltip("More")["Options"], Ui.Menu[Ui.MenuItem["Edit"]]].ToHtml().AsText();

        // Flux wraps such a button in its tooltip; what the dropdown adds belongs on the button inside it.
        var wrapper = Regex.Match(html, "<div[^>]*data-ui-tooltip[ >=][^>]*>").Value;
        var trigger = Regex.Match(html, "<button.*?>Options").Value;
        var panel = Regex.Match(trigger, "popovertarget=\"([^\"]+)\"").Groups[1].Value;

        Assert.NotEmpty(wrapper);
        Assert.DoesNotContain("popovertarget", wrapper, StringComparison.Ordinal);
        Assert.Contains("aria-haspopup=\"true\"", trigger, StringComparison.Ordinal);
        Assert.Contains("aria-controls=\"" + panel + "\"", trigger, StringComparison.Ordinal);
        Assert.Matches("<div id=\"" + Regex.Escape(panel) + "\"[^>]*data-ui-menu=\"\"", html);
    }

    [Fact]
    public void The_menu_is_a_popover_that_takes_focus_as_it_opens()
    {
        var html = Html(Ui.Menu[Ui.MenuItem["Edit"]]);

        var menu = Regex.Match(html, "<div[^>]*data-ui-menu=\"\"[^>]*>").Value;

        Assert.Contains("role=\"menu\"", menu, StringComparison.Ordinal);
        Assert.Contains("tabindex=\"-1\"", menu, StringComparison.Ordinal);
        Assert.Contains("popover=\"auto\"", menu, StringComparison.Ordinal);
        Assert.Contains(" autofocus", menu, StringComparison.Ordinal);
    }

    [Fact]
    public void It_opens_below_its_trigger_from_the_start_edge_five_pixels_off()
    {
        var html = Html(Ui.Menu[Ui.MenuItem["Edit"]]);

        var anchor = Regex.Match(html, "anchor-name:(--uidd-\\d+)").Groups[1].Value;

        Assert.Contains("position-anchor:" + anchor, html, StringComparison.Ordinal);
        Assert.Contains("inset-block-start:calc(anchor(end) + 5px)", html, StringComparison.Ordinal);
        Assert.Contains("inset-inline-start:calc(anchor(start) + 0px)", html, StringComparison.Ordinal);
        Assert.Contains("position-try-fallbacks:flip-block", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Ui.DropdownPosition.Top, Ui.DropdownAlign.End, "inset-block-end:calc(anchor(start) + 2px);inset-inline-end:calc(anchor(end) + -15px)")]
    [InlineData(Ui.DropdownPosition.Bottom, Ui.DropdownAlign.Center, "inset-block-start:calc(anchor(end) + 2px);inset-inline-start:calc(anchor(center) + -15px);translate:-50% 0")]
    [InlineData(Ui.DropdownPosition.Right, Ui.DropdownAlign.Start, "inset-inline-start:calc(anchor(end) + 2px);inset-block-start:calc(anchor(start) + -15px)")]
    [InlineData(Ui.DropdownPosition.Left, Ui.DropdownAlign.Center, "inset-inline-end:calc(anchor(start) + 2px);inset-block-start:calc(anchor(center) + -15px);translate:0 -50%")]
    public void Position_picks_the_side_and_Align_the_edge_with_the_gap_and_offset_measured_from_the_trigger(
        Ui.DropdownPosition position, Ui.DropdownAlign align, string expected)
    {
        var dropdown = Ui.Dropdown.Position(position).Align(align).Gap(2).Offset(-15)[Button["Options"], Ui.Menu[Ui.MenuItem["Edit"]]];

        var html = dropdown.ToHtml().AsText();

        Assert.Contains(expected, html, StringComparison.Ordinal);
    }

    [Fact]
    public void An_item_is_a_menuitem_button_with_its_words_and_nothing_else()
    {
        var html = Html(Ui.Menu[Ui.MenuItem["Edit"]]);

        var row = Row(html, "Edit");

        Assert.StartsWith("<button", row, StringComparison.Ordinal);
        Assert.Contains("type=\"button\"", row, StringComparison.Ordinal);
        Assert.Contains("role=\"menuitem\"", row, StringComparison.Ordinal);
        Assert.Contains("data-ui-menu-item=\"\"", row, StringComparison.Ordinal);
        Assert.Contains("tabindex=\"-1\"", row, StringComparison.Ordinal);
        // The room an icon would take, which the stylesheet shows only when a sibling row has one.
        Assert.Contains("data-indent=\"\"", row, StringComparison.Ordinal);
        Assert.DoesNotContain("<svg", row, StringComparison.Ordinal);
    }

    [Fact]
    public void An_icon_comes_before_the_words_and_a_shortcut_suffix_and_trailing_icon_after_them()
    {
        var html = Html(Ui.Menu[
            Ui.MenuItem.Icon(Ui.IconName.PencilSquare).Suffix("3").Kbd("⌘S").IconTrailing(Ui.IconName.ArrowUpRight)["Save"]
        ]);

        var row = Row(html, "Save");
        var words = row.IndexOf("Save", StringComparison.Ordinal);

        Assert.Contains("data-ui-menu-item-has-icon=\"\"", row, StringComparison.Ordinal);
        Assert.DoesNotContain("data-indent", row, StringComparison.Ordinal);
        Assert.Matches("<svg[^>]*data-ui-menu-item-icon", row);
        Assert.InRange(row.IndexOf("<svg", StringComparison.Ordinal), 0, words);
        Assert.InRange(row.IndexOf(">3<", StringComparison.Ordinal), words, row.Length);
        Assert.InRange(row.IndexOf(">⌘S<", StringComparison.Ordinal), words, row.Length);
        Assert.InRange(row.LastIndexOf("<svg", StringComparison.Ordinal), row.IndexOf(">⌘S<", StringComparison.Ordinal), row.Length);
        // Flux draws a menu's icons from the 20px set.
        Assert.Contains("viewBox=\"0 0 20 20\"", row, StringComparison.Ordinal);
    }

    [Fact]
    public void Danger_is_red_where_the_row_is_lit_and_a_row_has_no_highlight_of_its_own_under_the_pointer()
    {
        var html = Html(Ui.Menu[Ui.MenuItem.Danger["Delete"], Ui.MenuItem["Edit"]]);

        var danger = Row(html, "Delete");

        // One highlight, Flux's: data-active, which the runtime writes for the pointer and the menu for the
        // keyboard. A :hover beside it is a second lit row whenever the arrows move off the pointer's.
        Assert.Contains("data-active:text-red-600", danger, StringComparison.Ordinal);
        Assert.DoesNotContain("hover:text-red-600", danger, StringComparison.Ordinal);
        Assert.DoesNotContain("hover:bg-", Row(html, "Edit"), StringComparison.Ordinal);
        Assert.Contains("data-active:bg-zinc-50", Row(html, "Edit"), StringComparison.Ordinal);
        Assert.DoesNotContain("text-red-600", Row(html, "Edit"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_menu_asks_the_runtime_for_its_pointer_and_for_the_page_lock_and_a_hover_menu_for_no_lock()
    {
        var pressed = Ui.Dropdown[Button["Options"], Ui.Menu[Ui.MenuItem["Edit"]]].ToHtml().AsText();
        var hover = Ui.Dropdown.Hover()[Button["Options"], Ui.Menu[Ui.MenuItem["Edit"]]].ToHtml().AsText();
        var links = Ui.Dropdown[Button["Go"], Ui.Navmenu[Ui.NavmenuItem.Href("/a")["A"]]].ToHtml().AsText();
        var context = Ui.Context[Div["Area"], Ui.Menu[Ui.MenuItem["Copy"]]].ToHtml().AsText();

        var menu = Regex.Match(pressed, "<div[^>]*role=\"menu\"[^>]*>").Value;
        var hovered = Regex.Match(hover, "<div[^>]*role=\"menu\"[^>]*>").Value;

        Assert.Contains(" data-rask-menu-pointer=\"\"", menu, StringComparison.Ordinal);
        Assert.Contains(" data-rask-menu-cursor=\"\"", menu, StringComparison.Ordinal);
        Assert.Contains(" data-rask-lock=\"\"", menu, StringComparison.Ordinal);
        // Where the reader is in the menu is the runtime's, in the browser: no key handler, and no row tells
        // the page that the pointer came.
        Assert.DoesNotContain("data-rask-on-keydown", pressed, StringComparison.Ordinal);
        Assert.DoesNotContain("data-rask-on-pointerenter", pressed, StringComparison.Ordinal);
        Assert.DoesNotContain("data-rask-on-mouseenter", pressed, StringComparison.Ordinal);
        Assert.Contains(" data-rask-menu-pointer=\"\"", hovered, StringComparison.Ordinal);
        // Flux locks nothing under a menu the pointer opened: a page with no pointer would take it from the trigger.
        Assert.DoesNotContain("data-rask-lock", hovered, StringComparison.Ordinal);
        Assert.Matches("<nav[^>]* data-rask-lock=\"\"", links);
        Assert.Matches("<div[^>]*role=\"menu\"[^>]* data-rask-lock=\"\"|<div[^>]* data-rask-lock=\"\"[^>]*role=\"menu\"", context);
    }

    [Fact]
    public void A_disabled_item_is_a_disabled_button_and_runs_nothing()
    {
        var html = Html(Ui.Menu[Ui.MenuItem.Disabled(true).OnClick(() => { }).Href("/away")["Archive"]]);

        var row = Row(html, "Archive");

        Assert.StartsWith("<button", row, StringComparison.Ordinal);
        Assert.Contains(" disabled", row, StringComparison.Ordinal);
        Assert.DoesNotContain("href", row, StringComparison.Ordinal);
        Assert.DoesNotContain("data-rask-on", row, StringComparison.Ordinal);
    }

    [Fact]
    public void An_item_that_confirms_asks_on_the_button_its_pick_is_sent_from()
    {
        var html = Html(Ui.Menu[
            Ui.MenuItem.Danger.OnClick(() => { }).Confirm("Delete the partner?", heading: "Delete partner")["Delete"],
            Ui.MenuItem.OnClick(() => { })["Edit"]
        ]);

        var (delete, edit) = (Row(html, "Delete"), Row(html, "Edit"));

        Assert.StartsWith("<button", delete, StringComparison.Ordinal);
        Assert.Contains("data-rask-confirm=\"Delete the partner?\"", delete, StringComparison.Ordinal);
        Assert.Contains("data-rask-confirm-heading=\"Delete partner\"", delete, StringComparison.Ordinal);
        Assert.DoesNotContain("data-rask-confirm", edit, StringComparison.Ordinal);
    }

    [Fact]
    public void An_item_that_confirms_with_an_answer_asks_for_the_answer_it_waits_for()
    {
        var html = Html(Ui.Menu[Ui.MenuItem.OnClick(() => { }).Confirm("Leave?", expect: "leave")["Leave"]]);

        var row = Row(html, "Leave");

        Assert.Contains("data-rask-confirm=\"Leave?\"", row, StringComparison.Ordinal);
        Assert.Contains("data-rask-confirm-expect=\"leave\"", row, StringComparison.Ordinal);
    }

    [Fact]
    public void A_disabled_item_that_confirms_asks_nothing_as_it_sends_nothing()
    {
        var html = Html(Ui.Menu[Ui.MenuItem.Disabled(true).OnClick(() => { }).Confirm("Archive it?")["Archive"]]);

        Assert.DoesNotContain("data-rask-confirm", Row(html, "Archive"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_link_item_that_confirms_asks_on_the_link_the_browser_follows_after_a_yes()
    {
        var html = Html(Ui.Menu[
            Ui.MenuItem.Href("/logout").Confirm("Sign out now?", heading: "Sign out")["Sign out"],
            Ui.MenuItem.Href(new global::Rask.Core.Routing.RouteUrl("/settings", PageType: typeof(UiDropdownTests))).Confirm("Leave the list?")["Settings"]
        ]);

        var (away, inApp) = (Row(html, "Sign out"), Row(html, "Settings"));

        Assert.StartsWith("<a", away, StringComparison.Ordinal);
        Assert.Contains("href=\"/logout\"", away, StringComparison.Ordinal);
        Assert.Contains("data-rask-confirm=\"Sign out now?\"", away, StringComparison.Ordinal);
        Assert.Contains("data-rask-confirm-heading=\"Sign out\"", away, StringComparison.Ordinal);
        Assert.DoesNotContain("data-rask-on-click", away, StringComparison.Ordinal);
        Assert.Contains("data-rask-confirm=\"Leave the list?\"", inApp, StringComparison.Ordinal);
        Assert.DoesNotContain("data-rask-on-click", inApp, StringComparison.Ordinal);
    }

    [Fact]
    public void A_sign_out_item_reads_its_words_its_question_and_its_icon_from_the_catalog()
    {
        var item = () => Html(Ui.Menu[Ui.MenuItem.Href("/kilepes").SignOut()]);

        var (english, hungarian) = (Row(item(), "Sign out"), Row(KitCulture.In("hu-HU", item), "Kijelentkezés"));

        Assert.Contains("href=\"/kilepes\"", english, StringComparison.Ordinal);
        Assert.Contains("data-rask-confirm=\"Are you sure you want to sign out?\"", english, StringComparison.Ordinal);
        Assert.Contains("data-rask-confirm-heading=\"Sign out\"", english, StringComparison.Ordinal);
        Assert.Contains("data-ui-menu-item-has-icon", english, StringComparison.Ordinal);
        Assert.Contains("data-rask-confirm=\"Biztos ki szeretne jelentkezni?\"", hungarian, StringComparison.Ordinal);
        Assert.Contains("data-rask-confirm-heading=\"Kijelentkezés\"", hungarian, StringComparison.Ordinal);
    }

    [Fact]
    public void A_sign_out_item_keeps_the_words_and_the_question_it_was_given()
    {
        var html = Html(Ui.Menu[Ui.MenuItem.Href("/logout").Confirm("Leave Acme?").SignOut()["Log out"]]);

        var row = Row(html, "Log out");

        Assert.Contains("data-rask-confirm=\"Leave Acme?\"", row, StringComparison.Ordinal);
        Assert.DoesNotContain(">Sign out<", row, StringComparison.Ordinal);
    }

    [Fact]
    public void An_item_with_an_Href_is_a_link_that_is_still_a_menuitem()
    {
        var html = Html(Ui.Menu[Ui.MenuItem.Href("/settings")["Settings"]]);

        var row = Row(html, "Settings");

        Assert.StartsWith("<a", row, StringComparison.Ordinal);
        Assert.Contains("href=\"/settings\"", row, StringComparison.Ordinal);
        Assert.Contains("role=\"menuitem\"", row, StringComparison.Ordinal);
    }

    [Fact]
    public void KeepOpen_is_said_where_it_was_asked_for()
    {
        var onTheMenu = Html(Ui.Menu.KeepOpen(true)[Ui.MenuItem["Edit"]]);
        var onTheRows = Html(Ui.Menu[
            Ui.MenuItem.KeepOpen(true)["Edit"],
            Ui.MenuCheckbox.Value(true).KeepOpen(true)["Draft"],
            Ui.MenuRadioGroup.Value("a").KeepOpen(true)[Ui.MenuRadio.Value("a").KeepOpen(true)["Name"]],
            Ui.MenuSubmenu.Heading("More").KeepOpen(true)[Ui.MenuItem["Deep"]],
            Ui.MenuItem["Close"]
        ]);

        // The runtime closes the popover on a pick unless the row, or something around it, carries this.
        Assert.Matches("<div[^>]*data-ui-menu=\"\"[^>]*data-rask-keep-open=\"\"[^>]*role=\"menu\"", onTheMenu);
        Assert.Contains("data-rask-keep-open", Row(onTheRows, "Edit"), StringComparison.Ordinal);
        Assert.Contains("data-rask-keep-open", Row(onTheRows, "Draft"), StringComparison.Ordinal);
        Assert.Contains("data-rask-keep-open", Row(onTheRows, "Name"), StringComparison.Ordinal);
        Assert.Matches("<div[^>]*data-ui-menu-radio-group=\"\"[^>]*data-rask-keep-open=\"\"", onTheRows);
        Assert.Matches("<div[^>]*data-ui-menu=\"\"[^>]*data-rask-keep-open=\"\"[^>]*role=\"menu\"", onTheRows);
        Assert.DoesNotContain("data-rask-keep-open", Row(onTheRows, "Close"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_checkbox_row_says_whether_it_is_checked_and_draws_its_mark_only_then()
    {
        var html = Html(Ui.Menu[Ui.MenuCheckbox.Value(true)["Draft"], Ui.MenuCheckbox.Value(false)["Archived"]]);

        var on = Row(html, "Draft");
        var off = Row(html, "Archived");

        Assert.Contains("role=\"menuitemcheckbox\"", on, StringComparison.Ordinal);
        Assert.Contains("aria-checked=\"true\"", on, StringComparison.Ordinal);
        Assert.Contains("data-checked=\"\"", on, StringComparison.Ordinal);
        Assert.Contains("data-ui-menu-checkbox=\"\"", on, StringComparison.Ordinal);
        Assert.Contains("aria-checked=\"false\"", off, StringComparison.Ordinal);
        Assert.DoesNotContain("data-checked", off, StringComparison.Ordinal);
        // The mark keeps its room either way, so the words line up; unchecked, it is not displayed.
        Assert.Contains("<div class=\"w-7\"><div><svg", on, StringComparison.Ordinal);
        Assert.Contains("<div class=\"w-7\"><div class=\"hidden\"><svg", off, StringComparison.Ordinal);
    }

    [Fact]
    public void A_radio_group_checks_the_radio_whose_value_is_its_own()
    {
        var html = Html(Ui.Menu[
            Ui.MenuRadioGroup.Value("date")[
                Ui.MenuRadio.Value("name")["Name"],
                Ui.MenuRadio.Value("date")["Date"]
            ]
        ]);

        var chosen = Row(html, "Date");

        Assert.Matches("<div[^>]*data-ui-menu-radio-group=\"\"[^>]*role=\"group\"", html);
        Assert.Contains("role=\"menuitemradio\"", chosen, StringComparison.Ordinal);
        Assert.Contains("aria-checked=\"true\"", chosen, StringComparison.Ordinal);
        Assert.Contains("data-checked=\"\"", chosen, StringComparison.Ordinal);
        Assert.Contains("aria-checked=\"false\"", Row(html, "Name"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_radio_outside_a_group_is_checked_when_it_says_so()
    {
        var html = Html(Ui.Menu[Ui.MenuRadio.Checked(true)["Name"], Ui.MenuRadio["Date"]]);

        var name = Row(html, "Name");

        Assert.Contains("aria-checked=\"true\"", name, StringComparison.Ordinal);
        Assert.Contains("aria-checked=\"false\"", Row(html, "Date"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_checkbox_group_is_a_group_to_a_screen_reader()
    {
        var html = Html(Ui.Menu[Ui.MenuCheckboxGroup[Ui.MenuCheckbox.Value(true)["Draft"]]]);

        var group = Regex.Match(html, "<div[^>]*data-ui-menu-checkbox-group=\"\"[^>]*>").Value;

        Assert.Contains("role=\"group\"", group, StringComparison.Ordinal);
    }

    [Fact]
    public void A_separator_is_a_line_and_not_a_row()
    {
        var html = Html(Ui.Menu[Ui.MenuItem["Edit"], Ui.MenuSeparator, Ui.MenuItem["Delete"]]);

        var line = Regex.Match(html, "<div[^>]*data-ui-menu-separator=\"\"[^>]*>.*?</div></div>", RegexOptions.Singleline).Value;

        Assert.Contains("role=\"none\"", line, StringComparison.Ordinal);
        Assert.DoesNotContain("menuitem", line, StringComparison.Ordinal);
        Assert.DoesNotContain("tabindex", line, StringComparison.Ordinal);
    }

    [Fact]
    public void A_group_names_its_rows_and_carries_the_two_lines_the_stylesheet_chooses_between()
    {
        var html = Html(Ui.Menu[Ui.MenuGroup.Heading("Account")[Ui.MenuItem["Profile"]], Ui.MenuGroup[Ui.MenuItem["Logout"]]]);

        var groups = Regex.Matches(html, "<div[^>]*data-ui-menu-group=\"\"[^>]*role=\"group\"");

        Assert.Equal(2, groups.Count);
        Assert.Matches("<div[^>]*data-ui-menu-heading=\"\"[^>]*>.*?Account", html);
        Assert.Single(Regex.Matches(html, "data-ui-menu-heading"));
        Assert.Equal(2, Regex.Matches(html, "data-ui-menu-separator-top").Count);
        Assert.Equal(2, Regex.Matches(html, "data-ui-menu-separator-bottom").Count);
    }

    [Fact]
    public void A_submenu_row_carries_no_aria_of_its_own_and_its_flyout_is_the_menu_right_after_it()
    {
        var html = Html(Ui.Menu[Ui.MenuSubmenu.Heading("Sort by").Icon(Ui.IconName.ArrowsUpDown)[Ui.MenuItem["Name"]]]);

        var row = Row(html, "Sort by");

        Assert.Matches("<div[^>]*data-ui-menu-submenu=\"\"", html);
        Assert.Contains("role=\"menuitem\"", row, StringComparison.Ordinal);
        // As Flux writes it: the row says nothing about the flyout, and the flyout has no name and no id.
        Assert.DoesNotMatch(" aria-[a-z]+=", Regex.Match(row, "<button[^>]*>").Value);
        Assert.Contains("data-ui-menu-item-has-icon", row, StringComparison.Ordinal);
        // The runtime's safe area, with no value: the flyout is the element right after the row. And the
        // flyout is a menu of its own to the pointer.
        Assert.Contains(" data-rask-safe-area=\"\"", Regex.Match(row, "<button[^>]*>").Value, StringComparison.Ordinal);
        Assert.Matches("</button><div class=\"[^\"]*\" data-ui-menu=\"\" data-rask-menu-pointer=\"\" role=\"menu\" tabindex=\"-1\">", html);
        // The flyout is shown by the stylesheet, not by the top layer: only the menu itself is a popover.
        Assert.Single(Regex.Matches(html, "popover=\"auto\""));
    }

    [Fact]
    public void A_navmenu_is_a_nav_of_plain_links_with_no_menu_roles_and_no_cursor()
    {
        var html = Ui.Dropdown.End[
            Button["Olivia Martin"],
            Ui.Navmenu[
                Ui.NavmenuItem.Href("/account").Icon(Ui.IconName.User)["Account"],
                Ui.NavmenuItem.Href("/delete").Danger["Delete"]
            ]
        ].ToHtml().AsText();

        var link = Row(html, "Account");

        Assert.Matches("<nav[^>]*popover=\"auto\"[^>]*data-ui-navmenu=\"\"", html);
        Assert.StartsWith("<a", link, StringComparison.Ordinal);
        Assert.Contains("href=\"/account\"", link, StringComparison.Ordinal);
        Assert.Contains("data-ui-navmenu-item=\"\"", link, StringComparison.Ordinal);
        Assert.DoesNotContain("role=", html.Split("<nav", 2)[1], StringComparison.Ordinal);
        Assert.DoesNotContain("autofocus", html, StringComparison.Ordinal);
        // Flux's own bare "true": what opens is a list of links, not a `menu`.
        Assert.Contains("aria-haspopup=\"true\"", html, StringComparison.Ordinal);
        Assert.Contains("inset-inline-end:calc(anchor(end) + 0px)", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_dropdowns_on_a_page_do_not_share_an_id()
    {
        var html = Div[
            Ui.Dropdown[Button["One"], Ui.Menu[Ui.MenuItem["A"]]],
            Ui.Dropdown[Button["Two"], Ui.Menu[Ui.MenuItem["B"]]]
        ].ToHtml().AsText();

        var ids = Regex.Matches(html, " id=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();

        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(2, Regex.Matches(html, "popovertarget=\"([^\"]+)\"").Select(m => m.Groups[1].Value).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void A_page_that_owns_Open_has_the_runtime_show_or_hide_the_menu_to_match()
    {
        var uncontrolled = Html(Ui.Menu[Ui.MenuItem["Edit"]]);

        var open = Ui.Dropdown.Open(true)[Button["Options"], Ui.Menu[Ui.MenuItem["Edit"]]].ToHtml().AsText();

        Assert.DoesNotContain("data-rask-popover-open", uncontrolled, StringComparison.Ordinal);
        Assert.Contains("data-rask-popover-open=\"true\"", open, StringComparison.Ordinal);
        Assert.Contains("aria-expanded=\"true\"", open, StringComparison.Ordinal);
        // `data-open` follows the popover the runtime shows, and is the runtime's to write.
        Assert.Matches("<div[^>]*data-ui-dropdown=\"\"[^>]*data-rask-open-mark=\"uidd-\\d+-panel\"", open);
        Assert.DoesNotContain("data-open", open, StringComparison.Ordinal);
    }

    [Fact]
    public void A_hover_dropdown_asks_the_runtime_to_open_its_menu_under_the_pointer()
    {
        var hover = Ui.Dropdown.Hover()[Button["Options"], Ui.Menu[Ui.MenuItem["Edit"]]].ToHtml().AsText();
        var plain = Html(Ui.Menu[Ui.MenuItem["Edit"]]);

        Assert.Matches("<div[^>]* data-ui-dropdown[^>]* data-rask-hover=\"(uidd-\\d+-panel)\"", hover);
        Assert.Matches("<button[^>]* popovertarget=\"uidd-\\d+-panel\"", hover);
        Assert.DoesNotContain("data-rask-hover", plain, StringComparison.Ordinal);
    }

    [Fact]
    public void A_navmenu_item_with_nowhere_to_go_is_a_button()
    {
        var html = Ui.Navmenu[Ui.NavmenuItem.Icon(Ui.IconName.ArrowTurnDownRight)["Team"]].ToHtml().AsText();

        Assert.Matches("<button[^>]* data-ui-navmenu-item[^>]* type=\"button\"", html);
        Assert.Matches("<svg[^>]* data-navmenu-icon", html);
        Assert.DoesNotContain("<a", html, StringComparison.Ordinal);
    }

    [Fact]
    public void An_indented_navmenu_item_keeps_an_icons_room_empty_before_its_words()
    {
        var indented = Ui.NavmenuItem.Href("#").Indent()["Wireable LLC"].ToHtml().AsText();
        var plain = Ui.NavmenuItem.Href("#")["Wireable LLC"].ToHtml().AsText();

        Assert.Matches("^<a [^>]*data-ui-navmenu-item=\"\"[^>]*><div class=\"w-7\"></div>Wireable LLC</a>$", indented);
        Assert.DoesNotContain("w-7", plain, StringComparison.Ordinal);
    }

    [Fact]
    public void A_navmenu_separator_is_a_menus_line_under_the_navmenus_marker()
    {
        var html = Ui.NavmenuSeparator.ToHtml().AsText();

        Assert.Matches("^<div class=\"-mx-\\[\\.3125rem\\] my-\\[\\.3125rem\\]\" data-ui-navmenu-separator=\"\"><div[^>]* data-ui-separator", html);
        Assert.DoesNotContain("ui-menu-separator", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_navmenu_does_not_take_the_ink_of_what_it_hangs_from()
    {
        var html = Ui.Navmenu[Ui.NavmenuItem["Team"]].ToHtml().AsText();

        Assert.Contains("text-black", html, StringComparison.Ordinal);
        Assert.Contains("dark:text-white", html, StringComparison.Ordinal);
        Assert.DoesNotContain("text-inherit", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_navmenu_link_given_a_string_carries_no_click_handler_so_the_browser_follows_it()
    {
        var html = Ui.Navmenu[Ui.NavmenuItem.Href("https://status.example.test").OnClick(() => { })["Status"]].ToHtml().AsText();

        Assert.Contains("href=\"https://status.example.test\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-rask-on-click", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-rask-nav", html, StringComparison.Ordinal);
    }
}
