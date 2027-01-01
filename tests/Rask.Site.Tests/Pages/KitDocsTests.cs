using System.Net;
using System.Text.RegularExpressions;
using Rask.Site.Features;
using Rask.Site.Features.Components;
using Rask.Site.Kit;
using Rask.Site.Tests.Infrastructure;

namespace Rask.Site.Tests.Pages;

/// <summary>The UI tab: a page for each component of the kit, all in its menu, and the same page as Markdown.</summary>
public sealed partial class KitDocsTests
{
    public static TheoryData<string> Pages() => [.. KitPages.All.Select(static page => page.Address)];

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task A_page_stands_in_the_tab_with_its_sections_and_every_page_in_its_menu(string name)
    {
        var html = await SiteDocument.At(global::Rask.Site.Routes.KitComponentPage(name));

        var page = KitPages.Find(name)!;
        var ids = Regex.Matches(html, "<h[23][^>]*? id=\"([^\"]+)\"").Select(static m => m.Groups[1].Value).ToList();

        Assert.Contains("aria-current=\"page\"", Regex.Match(html, "<a[^>]*ui-tab[^>]*>").Value, StringComparison.Ordinal);
        Assert.Contains($">{page.Title}</h1>", html, StringComparison.Ordinal);
        Assert.Equal(page.Headings.Select(static h => h.Id), ids.Where(id => page.Headings.Any(h => string.Equals(h.Id, id, StringComparison.Ordinal))));
        Assert.All(KitPages.All, other => Assert.Contains($"href=\"{KitDocs.Page(other.Address)}\"", html, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void A_search_result_says_what_the_page_is_in_the_room_there_is(string name)
    {
        var page = KitPages.Find(name)!;

        var (title, description) = (page.SearchTitle, page.SearchDescription);

        Assert.InRange(title.Length, 20, 53);
        Assert.InRange(description.Length, 110, 160);
        Assert.StartsWith(page.Description, description, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void Its_markdown_reads_without_the_site(string name)
    {
        var twin = LlmsText.KitTwin(name);

        Assert.StartsWith($"# {KitPages.Find(name)!.Title}\n", twin, StringComparison.Ordinal);
        Assert.DoesNotContain("<!--", twin, StringComparison.Ordinal);
        Assert.All(Regex.Matches(Regex.Replace(twin, "```.*?```", "", RegexOptions.Singleline), @"\]\(([^)]+)\)").Select(static m => m.Groups[1].Value), static link => Assert.Matches("^(https://|#)", link));
    }

    [Theory]
    [InlineData("alert dialog", "alert-dialog")]
    [InlineData("loading indicator", "spinner")]
    [InlineData("spreadsheet", null)]
    public async Task The_menu_carries_what_a_component_is_found_by_beside_its_name_once_for_both_of_its_places(string typed, string? found)
    {
        var html = WebUtility.HtmlDecode(await SiteDocument.At(global::Rask.Site.Routes.KitIndexPage()));

        var entries = Regex.Matches(html, "<a[^>]*data-words=\"([^\"]+)\"[^>]*>([^<]+)</a>");
        Assert.Equal(KitPages.All.Count, entries.Count);
        var left = entries.Where(entry => Array.TrueForAll(typed.Split(' '), word => (entry.Groups[1].Value + " " + entry.Groups[2].Value).Contains(word, StringComparison.OrdinalIgnoreCase)))
            .Select(static entry => entry.Groups[1].Value.Split(' ')[0]).ToList();
        if (found is null)
        {
            Assert.Empty(left);
        }
        else
        {
            Assert.Contains(found, left);
        }
    }

    [Fact]
    public void The_llms_index_lists_every_page_after_the_guides_by_its_markdown()
    {
        var index = LlmsText.Index();

        var pages = index[index.IndexOf("## UI components", StringComparison.Ordinal)..];

        Assert.All(KitPages.All, page => Assert.Contains($"- [{page.Title}](https://rask.sh/ui/components/{page.Address}.md): {page.Description}\n", pages, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_front_page_names_every_component_and_shows_how_one_is_written()
    {
        var html = WebUtility.HtmlDecode(await SiteDocument.At(global::Rask.Site.Routes.KitIndexPage()));

        // The menu stands beside the page and in the phone's sheet: each search is named by a label of its own.
        var named = Regex.Matches(html, "<label[^>]* for=\"([^\"]+)\"[^>]*>Search components").Select(static m => m.Groups[1].Value).ToList();
        Assert.NotEmpty(named);
        Assert.Equal(named.Count, named.Distinct(StringComparer.Ordinal).Count());
        Assert.All(named, id => Assert.Contains($"id=\"{id}\"", html, StringComparison.Ordinal));
        Assert.Contains("Ui.CardHeader", Regex.Replace(html, "<[^>]+>", ""), StringComparison.Ordinal);
        Assert.All(KitPages.All, page => Assert.Contains($">{page.Title}</a>", html, StringComparison.Ordinal));
    }
}
