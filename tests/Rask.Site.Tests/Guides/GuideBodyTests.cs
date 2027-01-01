using Rask.Site.Tests.Infrastructure;

namespace Rask.Site.Tests.Guides;

/// <summary>A guide is drawn in the docs' frame: one title, its code in open panes with a button that copies it, its sections beside it, and its Markdown a press away.</summary>
public sealed class GuideBodyTests
{
    [Fact]
    public async Task A_guide_has_one_title_and_its_code_in_panes_with_a_copy_button()
    {
        var html = await SiteDocument.At("/docs/forms");

        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "<h1[ >]"));
        Assert.Contains("data-slot=\"code\"", html, StringComparison.Ordinal);
        Assert.Contains("data-rask-copy", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"On This Page\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_guide_offers_its_own_markdown_to_copy()
    {
        var html = await SiteDocument.At("/docs/forms");

        Assert.Contains("data-copy-page=\"/docs/forms.md\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_introduction_has_no_markdown_twin_to_copy()
    {
        var html = await SiteDocument.At("/docs");

        Assert.DoesNotContain("data-copy-page=", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_page_stands_under_the_bar_with_the_menu_and_the_search()
    {
        foreach (var path in new[] { "/docs", "/docs/forms", "/docs/components/dialog" })
        {
            var html = await SiteDocument.At(path);

            Assert.Contains("id=\"site-menu\"", html, StringComparison.Ordinal);
            Assert.Contains("id=\"site-search\"", html, StringComparison.Ordinal);
            Assert.Contains("data-menu-toggle", html, StringComparison.Ordinal);
        }
    }
}
