using System.Text.RegularExpressions;
using Rask.Core.Routing;
using Rask.Site.Features;
using Rask.Site.Features.Components;
using Rask.Site.Kit;

namespace Rask.Site.Tests.Pages;

/// <summary>Every address the site has answers with its own page: a guide at <c>/docs/&lt;guide&gt;/</c>, a component at <c>/docs/components/&lt;name&gt;/</c>; and no link of the site, of llms.txt or of the sitemap leads nowhere.</summary>
public sealed partial class SiteAddressTests
{
    [Fact]
    public void Every_guide_answers_at_its_own_address_with_the_guide_page()
    {
        foreach (var guide in GuideCatalog.All)
        {
            Assert.True(Resolves($"/docs/{guide.Slug}", out var last), $"/docs/{guide.Slug} has no page.");
            Assert.Equal(typeof(GuidePage), last);
        }
    }

    [Fact]
    public void Every_page_of_the_kit_answers_at_its_own_address_with_the_component_page()
    {
        foreach (var page in KitPages.All)
        {
            Assert.True(Resolves($"/docs/components/{page.Address}", out var last), $"/docs/components/{page.Address} has no page.");
            Assert.Equal(typeof(KitComponentPage), last);
        }
    }

    [Fact]
    public void A_page_of_the_kit_answers_with_the_slash_a_browser_writes_as_well()
    {
        Assert.True(Resolves("/docs/components/button/", out var last));
        Assert.Equal(typeof(KitComponentPage), last);
        Assert.True(Resolves("/docs/components/", out var index));
        Assert.Equal(typeof(KitIndexPage), index);
    }

    [Fact]
    public void The_index_of_the_components_is_the_components_page_and_not_a_guide()
    {
        Assert.True(Resolves("/docs/components", out var index));
        Assert.Equal(typeof(KitIndexPage), index);
        Assert.True(Resolves("/docs", out var docs));
        Assert.Equal(typeof(GuidesIndexPage), docs);
    }

    [Fact]
    public void The_old_addresses_are_gone()
    {
        // Written in two pieces: scripts/ that move addresses rewrite a whole one.
        Assert.False(Resolves("/docs/" + "guides/routing", out _));
        Assert.False(Resolves("/ui/" + "components/button", out _));
        Assert.Null(GuideCatalog.Find("guides"));
    }

    [Fact]
    public void Every_address_llms_txt_names_is_a_page()
    {
        var wrong = Addresses(LlmsText.Index()).Where(static path => !Resolves(path, out _)).ToList();

        Assert.True(wrong.Count == 0, "llms.txt names pages that are not there: " + string.Join(", ", wrong));
    }

    [Fact]
    public void Every_address_the_prerender_writes_is_a_page()
    {
        var wrong = new GuidePrerenderPaths().Paths().Where(static path => !Resolves(path, out _)).ToList();

        Assert.True(wrong.Count == 0, "The publish writes pages with no route: " + string.Join(", ", wrong));
    }

    private static bool Resolves(string path, out Type? last)
    {
        var there = RouteResolver.TryResolve(path, out var chain, out var isNotFound) && !isNotFound;
        last = there ? chain[^1] : null;
        return there;
    }

    private static IEnumerable<string> Addresses(string text) =>
        Written().Matches(text).Select(static match => "/docs/" + match.Groups["rest"].Value.TrimEnd('.').Split('#')[0].TrimEnd('/')).Distinct(StringComparer.Ordinal);

    [GeneratedRegex("""https://rask\.sh/docs/(?<rest>[^\s"'<>()\[\]\\{},;]+)""")]
    private static partial Regex Written();
}
