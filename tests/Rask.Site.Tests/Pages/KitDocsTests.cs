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

        Assert.Single(Regex.Matches(html, $"<a class=\"block[^>]*aria-current=\"page\"[^>]*href=\"{Regex.Escape(KitDocs.Page(name).ToString())}\""));
        Assert.Contains($">{page.Title}</h1>", html, StringComparison.Ordinal);
        Assert.Equal(page.Headings.Select(static h => h.Id), ids.Where(id => page.Headings.Any(h => string.Equals(h.Id, id, StringComparison.Ordinal))));
        Assert.All(KitPages.All, other => Assert.Contains($"href=\"{KitDocs.Page(other.Address)}\"", html, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void The_layout_the_app_has_of_a_page_is_the_one_its_markdown_has(string name)
    {
        var markers = KitDocument.Split(KitPages.Body(name)).OfType<KitLive>().Select(static live => new KitExampleEntry(live.Name, live.Room, live.IsBlock));

        Assert.Equal(KitPages.Find(name)!.Examples, markers);
        Assert.Equal(KitPages.Find(name)!.EmptyGaps, KitDocument.Gaps(KitDocument.Split(KitPages.Body(name))).Select(static (gap, i) => (gap, i)).Where(static x => x.gap.Blocks.Count == 0).Select(static x => x.i));
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task A_page_is_its_text_in_pieces_between_its_examples_and_the_code_of_each_inside_its_box(string name)
    {
        var html = await SiteDocument.At(global::Rask.Site.Routes.KitComponentPage(name));

        var examples = KitPages.Find(name)!.Examples.Count;
        var ids = Regex.Matches(html, "data-rask-opaque=\"\"[^>]*?id=\"([^\"]*~[^\"]*)\"|id=\"([^\"]*~[^\"]*)\"[^>]*?data-rask-opaque").Select(static m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).ToList();

        var address = $"/docs/components/{name}";
        Assert.Equal(Enumerable.Range(0, examples + 1).Except(KitPages.Find(name)!.EmptyGaps).Select(i => $"{address}~{i}").Concat(Enumerable.Range(0, examples).Select(i => $"{address}~c{i}")).Order(StringComparer.Ordinal), ids.Order(StringComparer.Ordinal));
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

    [Fact]
    public void The_llms_index_lists_every_page_after_the_guides_by_its_markdown()
    {
        var index = LlmsText.Index();

        var pages = index[index.IndexOf("## UI components", StringComparison.Ordinal)..];

        Assert.All(KitPages.All, page => Assert.Contains($"- [{page.Title}](https://rask.sh/docs/components/{page.Address}.md): {page.Description}\n", pages, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_front_page_names_every_component_and_shows_how_one_is_written()
    {
        var html = WebUtility.HtmlDecode(await SiteDocument.At(global::Rask.Site.Routes.KitIndexPage()));

        Assert.Contains("Ui.CardHeader", Regex.Replace(html, "<[^>]+>", ""), StringComparison.Ordinal);
        Assert.All(KitPages.All, page => Assert.Contains($">{page.Title}</a>", html, StringComparison.Ordinal));
    }
}
