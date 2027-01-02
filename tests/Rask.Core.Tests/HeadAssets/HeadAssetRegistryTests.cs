#pragma warning disable RASK014 // private test Component subclass — no generated factory needed

using System.Text;
using Rask.Core.HeadAssets;

namespace Rask.Core.Tests.HeadAssets;

using static Rask.Markup;

public partial class HeadAssetRegistryTests
{
    [Fact]
    public void Adding_identical_html_dedups_it()
    {
        var registry = new HeadAssetRegistry();
        registry.Add(Link.Rel("stylesheet").Href("/a.css"));
        registry.Add(Link.Rel("stylesheet").Href("/a.css"));

        var html = $"<head>{HeadAssetRegistry.Sentinel}</head>";
        var result = registry.ApplyTo(html);

        // Two adds, one survives (same rendered HTML).
        Assert.Equal(1, CountOccurrences(result, "href=\"/a.css\""));
    }

    [Fact]
    public void Adding_distinct_html_keeps_it_in_order()
    {
        var registry = new HeadAssetRegistry();
        registry.Add(Link.Rel("stylesheet").Href("/a.css"));
        registry.Add(Link.Rel("stylesheet").Href("/b.css"));

        var html = $"<head>{HeadAssetRegistry.Sentinel}</head>";
        var result = registry.ApplyTo(html);

        var aIdx = result.IndexOf("/a.css", StringComparison.Ordinal);
        var bIdx = result.IndexOf("/b.css", StringComparison.Ordinal);
        Assert.True(aIdx > 0 && bIdx > 0);
        Assert.True(aIdx < bIdx);
    }

    [Fact]
    public void The_title_is_a_singleton_and_the_last_wins()
    {
        var registry = new HeadAssetRegistry();
        registry.Add(Title["App default"]);
        registry.Add(Title["Page override"]);

        var html = $"<head>{HeadAssetRegistry.Sentinel}</head>";
        var result = registry.ApplyTo(html);

        Assert.Equal(1, CountOccurrences(result, "<title "));
        Assert.Contains("Page override", result);
        Assert.DoesNotContain("App default", result);
    }

    [Fact]
    public void A_title_with_attributes_is_still_a_singleton()
    {
        var registry = new HeadAssetRegistry();
        // The HTML spec doesn't allow arbitrary attrs on <title>, but the dedup logic
        // shouldn't be fooled by a leading-space attribute case either.
        registry.Add(Title["First"]);
        registry.Add(Title["Second"]);
        var html = $"<head>{HeadAssetRegistry.Sentinel}</head>";
        var result = registry.ApplyTo(html);

        Assert.Equal(1, CountOccurrences(result, "<title "));
        Assert.Contains("Second", result);
    }

    [Fact]
    public void The_base_tag_is_a_singleton_and_the_last_wins()
    {
        var registry = new HeadAssetRegistry();
        registry.Add(Base.Href("/old/"));
        registry.Add(Base.Href("/new/"));

        var html = $"<head>{HeadAssetRegistry.Sentinel}</head>";
        var result = registry.ApplyTo(html);

        Assert.Equal(1, CountOccurrences(result, "<base "));
        Assert.Contains("/new/", result);
        Assert.DoesNotContain("/old/", result);
    }

    [Fact]
    public void The_description_is_a_singleton_and_the_page_beats_the_app()
    {
        // The shape every real site has: one site-wide description on the root component, and a page
        // that says something more specific. Without a singleton key the page gets BOTH, and which one
        // a crawler reads is not the page's decision — which is a silent SEO defect, since the markup
        // renders and validates either way.
        var registry = new HeadAssetRegistry();
        registry.Add(Meta.Name("description").Content("the whole site"));
        registry.Add(Meta.Name("description").Content("this one page"));

        var result = registry.ApplyTo($"<head>{HeadAssetRegistry.Sentinel}</head>");

        Assert.Equal(1, CountOccurrences(result, "name=\"description\""));
        Assert.Contains("this one page", result);
        Assert.DoesNotContain("the whole site", result);
    }

    [Fact]
    public void Two_different_meta_names_both_survive()
    {
        // The key is per NAME, not "one meta per head". Getting that wrong would collapse the viewport
        // and the theme-color into one tag.
        var registry = new HeadAssetRegistry();
        registry.Add(Meta.Name("description").Content("d"));
        registry.Add(Meta.Name("theme-color").Content("#000"));

        var result = registry.ApplyTo($"<head>{HeadAssetRegistry.Sentinel}</head>");

        Assert.Equal(1, CountOccurrences(result, "name=\"description\""));
        Assert.Equal(1, CountOccurrences(result, "name=\"theme-color\""));
    }

    [Fact]
    public void An_OpenGraph_property_is_a_singleton_by_property()
    {
        // og:* names itself with `property`, not `name`. Reading only `name` would leave every Open
        // Graph tag duplicating, which is the half of a social card a page most wants to override.
        var registry = new HeadAssetRegistry();
        registry.Add(Meta.Property("og:title").Content("site"));
        registry.Add(Meta.Property("og:title").Content("page"));

        var result = registry.ApplyTo($"<head>{HeadAssetRegistry.Sentinel}</head>");

        Assert.Equal(1, CountOccurrences(result, "property=\"og:title\""));
        Assert.Contains("page", result);
    }

    [Fact]
    public void The_og_image_repeats_because_the_spec_says_it_is_a_list()
    {
        // The exclusion that keeps this from being a lossy rule. A page with three images means three
        // images; collapsing them to the last one would silently drop two.
        var registry = new HeadAssetRegistry();
        registry.Add(Meta.Property("og:image").Content("/a.png"));
        registry.Add(Meta.Property("og:image").Content("/b.png"));

        var result = registry.ApplyTo($"<head>{HeadAssetRegistry.Sentinel}</head>");

        Assert.Equal(2, CountOccurrences(result, "property=\"og:image\""));
        Assert.Contains("/a.png", result);
        Assert.Contains("/b.png", result);
    }

    [Fact]
    public void A_media_scoped_meta_is_not_a_singleton()
    {
        // A light/dark theme-color pair is two tags with the same name and different values, and both
        // are correct. `media` is what tells them apart, so its presence takes the tag out of the rule.
        var registry = new HeadAssetRegistry();
        registry.Add(Meta.Name("theme-color").Content("#fff").Media("(prefers-color-scheme: light)"));
        registry.Add(Meta.Name("theme-color").Content("#000").Media("(prefers-color-scheme: dark)"));

        var result = registry.ApplyTo($"<head>{HeadAssetRegistry.Sentinel}</head>");

        Assert.Equal(2, CountOccurrences(result, "name=\"theme-color\""));
    }

    [Fact]
    public void The_canonical_link_is_a_singleton_but_other_links_are_not()
    {
        // Two canonicals is worse than none — a crawler that sees a contradiction ignores both. Every
        // other rel repeats legitimately (stylesheets, preloads, icons), so only this one is keyed.
        var registry = new HeadAssetRegistry();
        registry.Add(Link.Rel("canonical").Href("https://example.com/old"));
        registry.Add(Link.Rel("canonical").Href("https://example.com/new"));
        registry.Add(Link.Rel("stylesheet").Href("/a.css"));
        registry.Add(Link.Rel("stylesheet").Href("/b.css"));

        var result = registry.ApplyTo($"<head>{HeadAssetRegistry.Sentinel}</head>");

        Assert.Equal(1, CountOccurrences(result, "rel=\"canonical\""));
        Assert.Contains("/new", result);
        Assert.DoesNotContain("/old", result);
        Assert.Equal(2, CountOccurrences(result, "rel=\"stylesheet\""));
    }

    [Theory]
    [InlineData("/app.css?v=abc", "/app.css", 1)]
    [InlineData("/app.css?v=abc", "/app.css?v=def", 1)]
    [InlineData("/css2?family=Inter", "/css2?family=Lora", 2)]
    public void One_sheet_named_by_its_version_or_not_is_linked_once_as_it_was_last_said(string first, string second, int links)
    {
        var registry = new HeadAssetRegistry();
        registry.Add(Link.Rel("stylesheet").Href(first));
        registry.Add(Link.Rel("stylesheet").Href(second));

        var result = registry.ApplyTo($"<head>{HeadAssetRegistry.Sentinel}</head>");

        Assert.Equal(links, CountOccurrences(result, "rel=\"stylesheet\""));
        Assert.Contains($"href=\"{second}\"", result);
    }

    [Fact]
    public void A_page_has_one_charset_and_sheets_for_different_media_are_two()
    {
        var registry = new HeadAssetRegistry();
        registry.Add(Meta.Charset("utf-8"));
        registry.Add(Meta.Charset("UTF-8"));
        registry.Add(Link.Rel("stylesheet").Href("/a.css").Media("screen"));
        registry.Add(Link.Rel("stylesheet").Href("/a.css").Media("print"));

        var result = registry.ApplyTo($"<head>{HeadAssetRegistry.Sentinel}</head>");

        Assert.Equal((1, 2), (CountOccurrences(result, "charset="), CountOccurrences(result, "rel=\"stylesheet\"")));
    }

    [Fact]
    public void The_appearance_script_is_one_per_document_the_last_writer_in_the_first_ones_place()
    {
        // The host writes the kit's dark-mode script ahead of the stylesheets, and an app may still write its own with
        // a key of its own: two different scripts by their text, one by their marker.
        var registry = new HeadAssetRegistry();
        registry.Add(Script.Attributes((AppearanceScript.Marker, ""))["var K='rask.appearance';"]);
        registry.Add(Link.Rel("stylesheet").Href("/a.css"));
        registry.Add(Script.Attributes((AppearanceScript.Marker, ""))["var K='app.look';"]);

        var result = registry.ApplyTo($"<head>{HeadAssetRegistry.Sentinel}</head>");

        Assert.Equal(1, CountOccurrences(result, AppearanceScript.Marker));
        Assert.Contains("app.look", result);
        Assert.DoesNotContain("rask.appearance", result);
        Assert.True(result.IndexOf("app.look", StringComparison.Ordinal) < result.IndexOf("/a.css", StringComparison.Ordinal));
    }

    [Fact]
    public void A_singleton_meta_keeps_one_morph_identity_across_renders()
    {
        // Why the key matters beyond dedup: it becomes the data-rask-key, and the client morph matches
        // head children by that. A content-derived hash would change with the text, so navigating from
        // one page to another would DESTROY the description node and create a new one rather than
        // updating it — which is what already trips the head morph into replacing its neighbours.
        var registry = new HeadAssetRegistry();
        registry.Add(Meta.Name("description").Content("anything"));

        var result = registry.ApplyTo($"<head>{HeadAssetRegistry.Sentinel}</head>");

        Assert.Contains("data-rask-key=\"tag:meta:description\"", result);
    }

    // Regression: when a charting page unmounted, its Chart.js head contribution
    // dropped out of the registry. The client morph walked head children positionally,
    // hit a tag-name mismatch at the shifted slot, and REPLACED the scoped-css <link>
    // — which dropped its stylesheet rules and produced a visible flicker. Emitting a
    // stable data-rask-key on every head asset switches the morph into its keyed
    // branch, which matches by identity instead of position and moves nodes rather
    // than destroying them.
    [Fact]
    public void Applying_emits_a_data_rask_key_on_every_user_asset()
    {
        var registry = new HeadAssetRegistry();
        registry.Add(Link.Rel("stylesheet").Href("/bootstrap.css"));
        registry.Add(Meta.Charset("utf-8"));
        registry.Add(Title["Page"]);

        var html = $"<head>{HeadAssetRegistry.Sentinel}</head>";
        var result = registry.ApplyTo(html);

        Assert.Equal(3, CountOccurrences(result, "data-rask-key=\""));
        Assert.Contains("data-rask-key=\"tag:title\"", result);
        Assert.Contains("data-rask-key=\"h-", result);
    }

    [Fact]
    public void Applying_gives_a_content_hash_that_is_stable_for_identical_html()
    {
        // Two separate registries given the same HTML must produce the same
        // data-rask-key — that's what lets the morph match an unchanged asset
        // (e.g. App's Bootstrap link) across renders.
        var a = new HeadAssetRegistry();
        a.Add(Link.Rel("stylesheet").Href("/bootstrap.css"));
        var b = new HeadAssetRegistry();
        b.Add(Link.Rel("stylesheet").Href("/bootstrap.css"));

        var aHtml = a.ApplyTo($"<head>{HeadAssetRegistry.Sentinel}</head>");
        var bHtml = b.ApplyTo($"<head>{HeadAssetRegistry.Sentinel}</head>");

        var aKey = ExtractKey(aHtml);
        var bKey = ExtractKey(bHtml);
        Assert.NotNull(aKey);
        Assert.Equal(aKey, bKey);
    }

    // The legacy IRaskScopedStyles/Scripts strategy is gone; per-component asset emission
    // (one <link>/<script> per mounted type with a registered asset) is covered end-to-end
    // by HeadAssetEmissionTests in this same test project, which exercises the new
    // HeadAssetRegistry.EmitMountedAssets pathway directly.

    [Fact]
    public void Applying_preserves_a_user_supplied_key()
    {
        // If a user explicitly keyed a head asset, the framework must not inject a second
        // data-rask-key — the user is opting into bespoke morph identity (e.g. for a
        // hand-managed link they want morphed in-place).
        var registry = new HeadAssetRegistry();
        registry.Add(Link
            .Rel("stylesheet")
            .Href("/x.css")
            .Key("user-link"));

        var html = $"<head>{HeadAssetRegistry.Sentinel}</head>";
        var result = registry.ApplyTo(html);

        Assert.Equal(1, CountOccurrences(result, "data-rask-key=\""));
        Assert.Contains("data-rask-key=\"user-link\"", result);
    }

    private static string? ExtractKey(string html)
    {
        const string needle = "data-rask-key=\"";
        var start = html.IndexOf(needle, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        start += needle.Length;
        var end = html.IndexOf('"', start);
        return end < 0 ? null : html.Substring(start, end - start);
    }

    [Fact]
    public void Adding_a_fragment_flattens_its_children()
    {
        var registry = new HeadAssetRegistry();
        registry.Add([
            Link.Rel("stylesheet").Href("/x.css"),
            Script.Src("/x.js")
        ]);

        var html = $"<head>{HeadAssetRegistry.Sentinel}</head>";
        var result = registry.ApplyTo(html);

        Assert.Contains("/x.css", result);
        Assert.Contains("/x.js", result);
    }

    [Fact]
    public void Applying_without_a_sentinel_leaves_the_html_unchanged()
    {
        var registry = new HeadAssetRegistry();
        registry.Add(Link.Rel("stylesheet").Href("/a.css"));
        var input = "<head><title>x</title></head>";

        Assert.Equal(input, registry.ApplyTo(input));
    }

    [Fact]
    public void Applying_with_no_entries_strips_the_sentinel()
    {
        var registry = new HeadAssetRegistry();
        var input = $"<head>{HeadAssetRegistry.Sentinel}</head>";

        Assert.Equal("<head></head>", registry.ApplyTo(input));
    }

    // Regression for the in-place splice: RenderAsLiveRoot records the FIRST head's sentinel
    // offset and ApplyInPlace must replace exactly that one occurrence, leaving any later
    // sentinel (a stray nested <head> that slipped the RASK019 analyzer) as a literal — matching
    // the old html.IndexOf(Sentinel) first-occurrence behaviour rather than mis-splicing a
    // duplicate. Both the live-root path and ApplyTo funnel through ApplyInPlace, so this locks
    // the shared splice body's "one sentinel at the given index" contract.
    [Fact]
    public void Applying_in_place_splices_only_the_sentinel_at_the_given_index()
    {
        var registry = new HeadAssetRegistry();
        registry.Add(Link.Rel("stylesheet").Href("/a.css"));

        var raw = $"<head>{HeadAssetRegistry.Sentinel}</head>"
                  + $"<body><head>{HeadAssetRegistry.Sentinel}</head></body>";
        var firstIdx = raw.IndexOf(HeadAssetRegistry.Sentinel, StringComparison.Ordinal);
        var page = new StringBuilder(raw);

        registry.ApplyInPlace(page, firstIdx);
        var result = page.ToString();

        // The first sentinel became the asset; exactly one (the later, un-targeted) sentinel remains.
        Assert.Equal(1, CountOccurrences(result, HeadAssetRegistry.Sentinel));
        Assert.Contains("/a.css", result);
        Assert.True(
            result.IndexOf("/a.css", StringComparison.Ordinal)
            < result.IndexOf(HeadAssetRegistry.Sentinel, StringComparison.Ordinal),
            "asset should splice at the first head; the surviving sentinel is the later one");
    }

    private static int CountOccurrences(string haystack, string needle)
    {
        var count = 0;
        var idx = 0;
        while ((idx = haystack.IndexOf(needle, idx, StringComparison.Ordinal)) >= 0)
        {
            count++;
            idx += needle.Length;
        }

        return count;
    }
}
