using Rask.Core.Routing;
using Rask.Testing;

namespace UiTests;

[Route("/parcels")]
public sealed partial class ParcelsPage : Component
{
    protected override Component? Render() =>
        Ui.SidebarMenu[
            Ui.SidebarMenuItem[Ui.SidebarMenuButton.Href(Routes.ParcelsPage())[Span["Parcels"]]],
            Ui.SidebarMenuItem[Ui.SidebarMenuButton.Href(Routes.TownsPage())[Span["Towns"]]],
            Ui.SidebarMenuItem[Ui.SidebarMenuButton.Href(Routes.TownsPage()).IsActive()[Span["Said"]]],
            Ui.SidebarMenuItem[Ui.SidebarMenuButton.Href(Routes.ParcelsPage()).IsActive(false)[Span["Denied"]]]
        ];
}

[Route("/towns")]
public sealed partial class TownsPage : Component
{
    protected override Component? Render() => P["Towns"];
}

public sealed partial class SidebarTests : ComponentTest
{
    private bool _open = true;

    private bool Open
    {
        get => _open;
        set => _open = value;
    }

    private static Seen Remembering(string? cookie)
    {
        var reader = new Reader();
        reader.SawSidebar(cookie);
        return new Seen(reader);
    }

    private sealed class Seen(Reader reader) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(Reader) ? reader : null;
    }

    private static string? State(Rendered page) => page.Find("[data-slot=\"sidebar\"]").Attribute("data-state");

    [Fact]
    public void A_sidebar_is_open_and_says_which_it_is_to_the_classes_that_read_it()
    {
        var page = Render(() => Ui.SidebarProvider[Ui.Sidebar.Right.Floating.Collapsible(Ui.SidebarCollapsible.Icon)["Menu"]]);

        var frame = page.Find("[data-slot=\"sidebar\"]");

        Assert.Equal("expanded", frame.Attribute("data-state"));
        Assert.Equal("", frame.Attribute("data-collapsible"));
        Assert.Equal("right", frame.Attribute("data-side"));
        Assert.Equal("floating", frame.Attribute("data-variant"));
        Assert.Equal("0 expanded", page.Find("[data-slot=\"sidebar-wrapper\"]").Attribute("data-rask-sidebar"));
    }

    [Theory]
    [InlineData("false", "collapsed")]
    [InlineData("true", "expanded")]
    [InlineData("<script>", "expanded")]
    [InlineData(null, "expanded")]
    public void The_first_byte_is_drawn_as_the_browser_left_it(string? cookie, string state)
    {
        var services = Remembering(cookie);

        var page = Render(() => Ui.SidebarProvider[Ui.Sidebar["Menu"]], services);

        Assert.Equal(state, State(page));
    }

    [Fact]
    public void What_is_remembered_wins_over_the_first_state_and_a_bound_member_over_both()
    {
        var services = Remembering("true");
        Open = false;

        var said = Render(() => Ui.SidebarProvider.Open(false)[Ui.Sidebar["Menu"]], services);
        var bound = Render(() => Ui.SidebarProvider.Bind(() => Open)[Ui.Sidebar["Menu"]], services);

        Assert.Equal("expanded", State(said));
        Assert.Equal("collapsed", State(bound));
    }

    [Fact]
    public async Task What_the_browser_did_reaches_the_member_and_its_answer_is_no_new_word_of_the_page()
    {
        var heard = new List<bool>();
        var page = Render(() => Ui.SidebarProvider.Bind(() => Open).OnOpenChange(heard.Add)[Ui.Sidebar.Collapsible(Ui.SidebarCollapsible.Icon)["Menu"]]);

        await page.On("[data-sidebar=\"state\"]").Change("collapsed");

        Assert.False(Open);
        Assert.Equal([false], heard);
        Assert.Equal("icon", page.Find("[data-slot=\"sidebar\"]").Attribute("data-collapsible"));
        Assert.Equal("0 collapsed", page.Find("[data-slot=\"sidebar-wrapper\"]").Attribute("data-rask-sidebar"));
    }

    [Fact]
    public async Task A_page_that_closes_it_itself_says_so_as_a_new_word()
    {
        var page = Render(() => Ui.SidebarProvider.Bind(() => Open)[Ui.Sidebar["Menu"], Ui.Button.Id("mine").OnClick(() => Open = !Open)["Turn"]]);

        await page.On("#mine").Click();

        Assert.Equal("1 collapsed", page.Find("[data-slot=\"sidebar-wrapper\"]").Attribute("data-rask-sidebar"));
    }

    [Fact]
    public void One_that_cannot_close_is_a_plain_panel()
    {
        var page = Render(() => Ui.SidebarProvider[Ui.Sidebar.Collapsible(Ui.SidebarCollapsible.None)["Menu"]]);

        Assert.Empty(page.FindAll("[data-slot=\"sidebar-container\"]"));
        Assert.Equal("Menu", page.Find("[data-slot=\"sidebar\"]").TextContent);
    }

    [Fact]
    public void The_link_to_the_page_on_screen_is_lit_and_what_the_page_says_wins()
    {
        var page = Visit("/parcels");

        var lit = page.FindAll("[data-active]").Select(static link => link.TextContent).ToArray();

        Assert.Equal(["Parcels", "Said"], lit);
        Assert.Equal(lit, page.FindAll("[aria-current=\"page\"]").Select(static link => link.TextContent));
    }

    [Fact]
    public void A_row_is_a_button_that_submits_nothing_and_a_link_with_an_address()
    {
        var page = Render(() => Ui.SidebarMenuItem[
            Ui.SidebarMenuButton.Lg.Outline["One"], Ui.SidebarMenuButton.Href("https://example.com")["Two"], Ui.SidebarMenuAction.ShowOnHover().Aria("label", "More")[Lucide.Ellipsis]]);

        var row = page.Find("button[data-sidebar=\"menu-button\"]");

        Assert.Equal("button", row.Attribute("type"));
        Assert.Equal("lg", row.Attribute("data-size"));
        Assert.Equal("https://example.com", page.Find("a").Attribute("href"));
        Assert.Null(page.Find("a").Attribute("type"));
        Assert.Equal("button", page.Find("[data-sidebar=\"menu-action\"]").Attribute("type"));
    }

    [Fact]
    public void The_words_beside_an_icon_stand_once_in_the_page()
    {
        var page = Render(() => Ui.SidebarMenuButton.Tooltip("Towns")[Lucide.Map, Span["Towns"]]);

        var bubble = page.Find("[data-slot=\"tooltip-content\"]");

        Assert.Equal("Towns", page.Find("button").TextContent);
        Assert.Equal("Towns", bubble.Attribute("data-words"));
        Assert.Equal(bubble.Attribute("id"), page.Find("button").Attribute("data-rask-tooltip"));
    }

    [Fact]
    public void A_heading_that_folds_its_group_is_a_button_and_a_plain_one_is_not()
    {
        var page = Render(() => Div[
            Ui.SidebarGroupLabel["Plain"],
            Ui.Collapsible.Open()[Ui.CollapsibleTrigger[Ui.SidebarGroupLabel["Folds"]], Ui.CollapsibleContent["Rows"]]]);

        var folds = page.Find("button");

        Assert.Equal("Folds", folds.TextContent);
        Assert.Equal("true", folds.Attribute("aria-expanded"));
        Assert.Equal("button", folds.Attribute("type"));
    }

    [Fact]
    public void The_trigger_is_a_button_named_by_its_words_and_takes_every_step_of_one()
    {
        var page = Render(() => Div[Ui.SidebarTrigger, Ui.SidebarTrigger.Outline.Disabled()]);

        var triggers = page.FindAll("button[data-sidebar=\"trigger\"]");

        Assert.Equal(["Toggle Sidebar", "Toggle Sidebar"], triggers.Select(static t => t.TextContent));
        Assert.Contains("ui-button-variant-ghost", triggers[0].Attribute("class"), StringComparison.Ordinal);
        Assert.Contains("ui-button-variant-outline", triggers[1].Attribute("class"), StringComparison.Ordinal);
        Assert.NotNull(triggers[1].Attribute("disabled"));
    }

    [Fact]
    public async Task A_search_in_a_sidebar_binds_as_an_input_does()
    {
        var text = new Text();
        var page = Render(() => Ui.SidebarInput.Bind(() => text.Align));

        await page.On("input").Change("right");

        Assert.Equal("right", text.Align);
        Assert.Contains("ui-sidebar-input", page.Find("input").Attribute("class"), StringComparison.Ordinal);
    }
}
