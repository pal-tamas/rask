using System.Text.Encodings.Web;
using Rask.Site.Features;
using Rask.Site.Tests.Infrastructure;

#pragma warning disable RASK014 // tests construct page components directly to drive ToHtml()

namespace Rask.Site.Tests.Pages;

using static Rask.Markup;

// The Guides section: the Markdown component (renders docs/*.md with Markdig + SPA link rewriting),
// the GuideCatalog (embedded-doc lookup), and the index/detail pages.
public sealed partial class GuidesTests : ComponentTest
{
    [Fact]
    public void Markdown_renders_headings_and_inline_markup()
    {
        var html = Markdown.Source("# Title\n\nHello **world**.").ToHtml();

        Assert.Contains("<div class=\"markdown-body prose\">", html);
        Assert.Contains("Title", html);
        Assert.Contains("<strong>world</strong>", html);
    }

    [Fact]
    public void Markdown_renders_reference_style_MDN_links_as_real_anchors()
    {
        // The element catalog in docs/elements.md links all ~104 tags to MDN reference-style, with the
        // definitions collected at the end — inline URLs that long would bury the prose. A renderer
        // that did not resolve them would print the literal "[`a`][a]" on the docs site, so this pins
        // that the site's pipeline does.
        var html = Markdown.Source(
                "[`video`][video], [`wbr`][wbr]:\n\n"
                + "<!-- a comment between the prose and the definitions -->\n\n"
                + "[video]: https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/video\n"
                + "[wbr]: https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/wbr\n")
            .ToHtml();

        Assert.Contains(
            "href=\"https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/video\"",
            html,
            StringComparison.Ordinal);
        Assert.DoesNotContain("[`video`][video]", html, StringComparison.Ordinal);
        // The definition lines must be consumed, not printed as text below the catalog.
        Assert.DoesNotContain("[wbr]:", html, StringComparison.Ordinal);
    }

    [Fact]
    public void An_internal_guide_link_is_rewritten_to_its_SPA_route() =>
        Assert.Contains($"href=\"{Rask.Site.Routes.GuidePage("routing")}/\" data-rask-nav", Markdown.Source("[Routing](routing.md)").ToHtml());

    [Fact]
    public void Fragment_and_subdirectory_links_are_rewritten()
    {
        Assert.Contains($"href=\"{Rask.Site.Routes.GuidePage("forms")}/#binding\" data-rask-nav", Markdown.Source("[x](forms.md#binding)").ToHtml());
        Assert.Contains($"href=\"{Rask.Site.Routes.GuidePage("indexeddb")}/\" data-rask-nav",
            Markdown.Source("[x](apis/indexeddb.md)").ToHtml());
    }

    [Fact]
    public void A_climbing_link_to_a_guide_is_rewritten_to_its_SPA_route() =>
        // docs/apis/*.md link the capability table as "../browser-apis-reference.md". Reading every "../" as
        // the repo root sent all of those to a GitHub URL with no file behind it — a dead link on every
        // browser-API page, and the one internal link a crawler would follow between them sent off-site.
        Assert.Contains($"href=\"{Rask.Site.Routes.GuidePage("browser-apis-reference")}/\" data-rask-nav",
            Markdown.Source("[table](../browser-apis-reference.md)").SourcePath("apis/geolocation.md").ToHtml());

    [Fact]
    public void A_repository_link_is_rewritten_to_the_file_on_GitHub_resolved_from_its_own_folder()
    {
        // Two ways a link out of docs/ went wrong. A target that was not Markdown was left RELATIVE, so on
        // /docs/guides/outbox it pointed at /docs/tests/…, which does not exist. And a "../" link kept only its
        // file NAME, so a benchmark's own README became the repository's README.
        var html = Markdown
            .Source("[tests](../tests/Rask.Tests) and [baselines](../tests/Rask.Benchmarks.Sqlite/Baselines/README.md)")
            .ToHtml();

        Assert.Contains("href=\"https://github.com/pal-tamas/rask/blob/main/tests/Rask.Tests\"", html);
        Assert.Contains(
            "href=\"https://github.com/pal-tamas/rask/blob/main/tests/Rask.Benchmarks.Sqlite/Baselines/README.md\"",
            html);
    }

    [Fact]
    public void A_doc_outside_docs_that_shares_a_guide_name_is_that_file_and_not_the_guide()
    {
        // Resolved by WHERE the link lands, not by its leaf alone: sqlite.md in a benchmark folder is not the
        // SQLite guide, however convenient the name.
        var html = Markdown.Source("[notes](../tests/Bench/sqlite.md)").ToHtml();

        Assert.Contains("href=\"https://github.com/pal-tamas/rask/blob/main/tests/Bench/sqlite.md\"", html);
        Assert.DoesNotContain("data-rask-nav", html);
    }

    [Fact]
    public void A_repository_root_link_is_rewritten_to_GitHub() =>
        Assert.Contains("href=\"https://github.com/pal-tamas/rask/blob/main/README.md\"",
            Markdown.Source("[readme](../README.md)").ToHtml());

    [Fact]
    public void External_and_anchor_links_are_left_untouched()
    {
        var html = Markdown.Source("[g](https://example.com) and [a](#section)").ToHtml();

        Assert.Contains("href=\"https://example.com\"", html);
        Assert.DoesNotContain("/guides/", html);
    }

    [Fact]
    public void Reading_the_markdown_of_a_known_slug_returns_its_content()
    {
        var md = GuideCatalog.ReadMarkdown("routing");

        Assert.NotNull(md);
        Assert.Contains("# Routing", md);
    }

    [Fact]
    public void Reading_the_markdown_of_an_unknown_slug_returns_null() =>
        Assert.Null(GuideCatalog.ReadMarkdown("does-not-exist"));

    [Fact]
    public void Every_curated_catalog_slug_has_an_embedded_doc()
    {
        // Guards against a typo'd slug in the catalog: every listed guide must resolve to an embedded
        // docs/{slug}.md, or its sidebar/index entry would 404.
        foreach (var g in GuideCatalog.All)
        {
            Assert.NotNull(GuideCatalog.ReadMarkdown(g.Slug));
        }
    }

    [Fact]
    public void Every_embedded_doc_is_in_the_catalog()
    {
        // The reverse guard: every user-facing doc embedded from docs/**/*.md must appear in the catalog,
        // so a doc can't be added to the repo yet silently hidden from the site. docs/README.md is the
        // docs index (the guides index page itself is its on-site equivalent) — the one exception.
        var slugs = GuideCatalog.All.Select(g => g.Slug).ToHashSet(StringComparer.Ordinal);
        var embedded = typeof(GuideCatalog).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith("raskdoc/", StringComparison.Ordinal) && n.EndsWith(".md", StringComparison.Ordinal))
            .Select(n => n["raskdoc/".Length..^".md".Length])
            .Where(leaf => leaf != "README");

        foreach (var leaf in embedded)
        {
            Assert.True(slugs.Contains(leaf), $"docs/{leaf}.md is embedded but missing from GuideCatalog.All.");
        }
    }

    [Fact]
    public void A_guide_page_for_a_known_slug_renders_the_guide_chrome_with_a_markdown_body()
    {
        // GuidePage delegates to GuideChrome (a DI-ctor component), so it renders through a live context.
        var html = Rendered.Render(new GuidePage { Slug = "routing" }, TestServices.Default()).Html;

        Assert.Contains("markdown-body", html);
        Assert.Contains("All guides", html); // the back link
        Assert.Contains("guide-chapters", html); // the Chapters TOC
    }

    [Fact]
    public void A_page_that_is_gone_says_where_its_subject_is()
    {
        foreach (var (slug, place) in GuideCatalog.Elsewhere)
        {
            var html = Rendered.Render(new GuidePage { Slug = slug }, TestServices.Default()).Html;

            var isGuide = GuideCatalog.Find(place) is not null;
            Assert.Contains(isGuide ? $"href=\"/docs/guides/{place}/\"" : $"href=\"https://github.com/pal-tamas/rask/blob/main/{place}\"", html);
            Assert.True(isGuide || File.Exists(Path.Combine(RepoPaths.Root, place)), $"{slug} leads to {place}, which is not there.");
        }
    }

    [Fact]
    public void Every_address_a_guide_ever_had_still_answers()
    {
        using var stream = typeof(GuideHistory).Assembly.GetManifestResourceStream(GuideHistory.ResourceName);
        using var history = new StreamReader(stream!);

        var ever = history.ReadToEnd().Split('\n').Select(static line => line.Trim())
            .Where(static line => line.StartsWith("docs/", StringComparison.Ordinal) && line.EndsWith(".md", StringComparison.Ordinal))
            .Select(static line => Path.GetFileNameWithoutExtension(line)).Where(static slug => slug != "README").Distinct(StringComparer.Ordinal);
        var dead = ever.Where(static slug => GuideCatalog.Find(GuideCatalog.Resolve(slug)) is null && !GuideCatalog.Elsewhere.ContainsKey(slug)).ToArray();

        Assert.True(dead.Length == 0, "Say where these pages' subjects are now, in GuideCatalog.Moved or Elsewhere: " + string.Join(", ", dead));
    }

    [Fact]
    public void No_two_guides_have_one_address() =>
        Assert.Equal(GuideCatalog.All.Select(static guide => guide.Slug).Distinct(StringComparer.Ordinal), GuideCatalog.All.Select(static guide => guide.Slug));

    [Fact]
    public void A_moved_guide_leads_to_one_that_is_there()
    {
        foreach (var (from, to) in GuideCatalog.Moved)
        {
            Assert.True(GuideCatalog.Find(to) is not null, $"{from} leads to {to}, which is no guide.");
        }
    }

    [Fact]
    public void A_guide_page_for_an_unknown_slug_renders_not_found()
    {
        var html = Rendered.Render(new GuidePage { Slug = "nope" }, TestServices.Default()).Html;

        Assert.Contains("No guide found", html);
        Assert.DoesNotContain("markdown-body", html);
    }

    [Fact]
    public void The_guides_index_page_renders_every_group_and_guide()
    {
        var html = new GuidesIndexPage().ToHtml();

        foreach (var group in GuideCatalog.GroupOrder)
        {
            // Group headings are Text-encoded (e.g. "Browser & devices" → "Browser &amp; devices").
            Assert.Contains($">{HtmlEncoder.Default.Encode(group)}<", html);
        }

        Assert.Contains("Getting started", html);
        Assert.Contains($"href=\"{Rask.Site.Routes.GuidePage("routing")}/\"", html);
    }
}
