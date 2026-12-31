using Rask.Testing;

namespace UiTests;

public sealed partial class NavigationMenuTests : ComponentTest
{
    private static Component Item(string name) => Ui.NavigationMenuItem[Ui.NavigationMenuTrigger[name], Ui.NavigationMenuContent[Ui.NavigationMenuLink.Href("#")[name + " in full"]]];

    [Fact]
    public void Each_trigger_is_followed_by_the_panel_it_opens()
    {
        var page = Render(static () => Ui.NavigationMenu[Ui.NavigationMenuList[Item("Guides"), Item("Parts")]]);

        var panels = page.FindAll("[data-rask-navigation-panel]");

        Assert.Equal(["Guides in full", "Parts in full"], panels.Select(static p => p.TextContent));
        Assert.Equal(panels.Select(static p => p.Attribute("id")), page.FindAll("[data-slot=\"navigation-menu-trigger\"]").Select(static t => t.Attribute("popovertarget")));
        Assert.All(panels, static p => Assert.Equal("bottom start 8 0", p.Attribute("data-rask-place")));
    }

    [Fact]
    public void The_menu_says_which_edge_its_panels_line_up_with()
    {
        var page = Render(static () => Ui.NavigationMenu.Align(Ui.Align.End)[Ui.NavigationMenuList[Item("Guides")]]);

        var panel = page.Find("[data-rask-navigation-panel]");

        Assert.Equal("end", panel.Attribute("data-align"));
    }

    [Fact]
    public void A_menu_in_a_panel_has_panels_of_its_own_and_not_the_one_around_it()
    {
        var page = Render(static () => Ui.NavigationMenu[Ui.NavigationMenuList[Ui.NavigationMenuItem[Ui.NavigationMenuTrigger["Outer"], Ui.NavigationMenuContent[Ui.NavigationMenu[Ui.NavigationMenuList[Item("Inner")]]]]]]);

        var panels = page.FindAll("[data-rask-navigation-panel]");

        Assert.Equal(2, panels.Count);
        Assert.Equal(2, panels.Select(static p => p.Attribute("id")).Distinct().Count());
    }

    [Fact]
    public void A_link_to_the_page_shown_says_so()
    {
        var page = Render(static () => Div[Ui.NavigationMenuLink.Href("#")["Other"], Ui.NavigationMenuLink.Href("#").Active()["This"]]);

        var link = page.Find("[aria-current=\"page\"]");

        Assert.Equal("This", link.TextContent);
        Assert.Equal("", link.Attribute("data-active"));
    }
}
