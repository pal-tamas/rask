using System.Text.Json;
using Rask.Site.Features;
using Rask.Site.Frame;
using Rask.Site.Kit;

namespace Rask.Site.Tests.Layout;

/// <summary>The left menu and the search are made out of the pages that exist, and the frame draws them.</summary>
public sealed partial class SiteMenusTests : ComponentTest
{
    [Fact]
    public void Every_page_of_the_kit_and_every_guide_is_in_the_menu_once()
    {
        var links = SiteMenus.Groups().SelectMany(static group => group.Links).ToList();

        Assert.Equal(links.Count, links.Select(static link => link.Address).Distinct(StringComparer.Ordinal).Count());
        foreach (var page in KitPages.All)
        {
            Assert.Contains(links, link => string.Equals(link.Address, SiteAddress.Components + "/" + page.Address, StringComparison.Ordinal));
        }

        foreach (var guide in GuideCatalog.All)
        {
            Assert.Contains(links, link => string.Equals(link.Address, SiteAddress.Guide(guide.Slug), StringComparison.Ordinal));
        }
    }

    [Fact]
    public void The_search_index_names_each_page_with_its_group_and_address()
    {
        using var index = JsonDocument.Parse(SiteMenus.SearchIndex());
        var entries = index.RootElement.EnumerateArray().ToList();

        Assert.Equal(SiteMenus.Groups().Sum(static group => group.Links.Count), entries.Count);
        Assert.All(entries, entry =>
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty("n").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty("g").GetString()));
            Assert.StartsWith("/", entry.GetProperty("a").GetString(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public void The_bar_has_the_search_the_menu_button_and_the_sections_that_exist()
    {
        var html = Render(() => SiteBar.Address(SiteRoutes.Of).Menu(true).Current(SiteAddress.Docs)).Html;

        Assert.Contains("data-search", html, StringComparison.Ordinal);
        Assert.Contains("data-menu-toggle", html, StringComparison.Ordinal);
        Assert.Contains("aria-controls=\"site-menu\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"site-search\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-current=\"page\" href=\"/docs/\"", html, StringComparison.Ordinal);
        Assert.Contains(">Charts<", html, StringComparison.Ordinal);
    }

    [Fact]
    public void The_menu_marks_the_page_being_read_once()
    {
        var current = SiteMenus.Groups()[^1].Links[0].Address;

        var html = Render(() => SiteMenu.Groups(SiteMenus.Groups()).Address(SiteRoutes.Of).Current(current)).Html;

        Assert.Contains("id=\"site-menu\"", html, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "aria-current=\"page\""));
    }

    [Fact]
    public void A_page_without_the_left_menu_has_the_button_open_the_tabs_on_a_phone()
    {
        var html = Render(() => SiteBar.Address(SiteRoutes.Of).Menu(false)).Html;

        Assert.Contains("aria-controls=\"site-tabs\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"site-tabs\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"site-menu\"", html, StringComparison.Ordinal);
    }
}
