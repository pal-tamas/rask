using Rask.Site.Features;

namespace Rask.Site.Tests;

using static Rask.Markup;

/// <summary>
/// Every "read the guide" link on the landing page points at a guide that exists.
/// </summary>
/// <remarks>
/// <para>
/// The cards are the site's main way into the documentation — each one names a feature and opens the
/// guide about it. The slug is a bare string in the markup, and nothing about a wrong one is visible
/// from inside this repo: the docs are a different application, published to a different directory, so
/// a renamed or deleted guide leaves a card that builds, renders, styles correctly, and 404s. On the
/// framework's own front door.
/// </para>
/// <para>
/// Asserted against what the docs app itself reads, <see cref="GuideCatalog.ReadMarkdown" />: a file of
/// <c>docs/</c> or a page written in the code. A second hand-written list is the thing that goes stale.
/// </para>
/// </remarks>
public sealed partial class GuideLinkTests : ComponentTest
{
    [Fact]
    public void Every_guide_link_on_the_page_resolves_to_a_doc_that_exists()
    {
        var slugs = GuideSlugs();

        // Guard the extractor itself. A regex that silently matched nothing would make the assertion
        // below pass on a page with no links at all, which is the failure this file exists to catch.
        Assert.True(
            slugs.Count >= 20,
            $"only {slugs.Count} guide link(s) were found in the rendered page — the extractor is "
            + "probably not matching the markup any more, which would make this test vacuous.");

        var missing = slugs
            .Where(static slug => GuideCatalog.ReadMarkdown(slug) is null)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            missing.Length == 0,
            $"The landing page links to {string.Join(", ", missing)}, which are no guides. "
            + "Every card opens /guides/{slug} in the docs app, so these render as 404s on the "
            + "framework's front door.");
    }

    [Fact]
    public void Every_guide_link_leaves_the_app_safely()
    {
        // target="_blank" without rel="noopener" hands the opened page a live window.opener back into
        // this one. The framework's own site is the last place to demonstrate that.
        var html = Render();

        var blank = Occurrences(html, "target=\"_blank\"");
        var noopener = Occurrences(html, "rel=\"noopener\"");

        Assert.True(
            noopener >= blank,
            $"the page has {blank} target=\"_blank\" link(s) but only {noopener} carry rel=\"noopener\".");
    }

    private static string Render() => Rendered.Render(() => HomePage).Html;

    private static List<string> GuideSlugs()
    {
        // Root-relative now. The cards used to carry a relative "docs/guides/…" on a bare <a>, which
        // reloaded the whole app on every click; they are NavLinks over a generated RouteUrl, and that
        // is absolute.
        var matches = System.Text.RegularExpressions.Regex.Matches(
            Render(),
            "href=\"/docs/guides/(?<slug>[a-z0-9-]+)/\"");

        return matches.Select(m => m.Groups["slug"].Value).ToList();
    }

    private static int Occurrences(string haystack, string needle)
    {
        var count = 0;
        var cursor = 0;
        while (true)
        {
            var hit = haystack.IndexOf(needle, cursor, StringComparison.Ordinal);
            if (hit < 0)
            {
                return count;
            }

            count++;
            cursor = hit + needle.Length;
        }
    }
}
