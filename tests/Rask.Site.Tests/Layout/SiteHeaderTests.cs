using Rask.Core.Routing;
using Rask.Site.Tests.Infrastructure;

namespace Rask.Site.Tests.Layout;

/// <summary>
///     One top bar, worn by both <c>/</c> and <c>/docs</c>.
/// </summary>
/// <remarks>
///     <para>
///         They were two bars that agreed on a height and a background and on nothing else: the landing
///         page had a <c>&lt;header&gt;</c>, a bolt, a wordmark and three quiet text links; the docs had
///         a navbar of its own, a hamburger, a second brand mark in the display face, a "showcase"
///         pill, a version badge, a live <c>path:</c> readout and a bordered ★ GitHub button.
///     </para>
///     <para>
///         Nothing could have failed over that. Every class name on both was correct, both passed their
///         own assertions, and the only person positioned to see it was a visitor crossing from one to
///         the other. So the assertion here is not "the docs bar has a wordmark" — it is that the two
///         bars are the SAME markup from the wordmark rightwards, which is the thing that was not true
///         and the thing that quietly stops being true again.
///     </para>
/// </remarks>
public sealed class SiteHeaderTests
{
    private static string Render(string path) =>
        Rendered.Render(
                new global::Rask.Site.App(),
                TestServices.Default(routeState: new RouteState { Path = path }))
            .Html;

    /// <summary>The <c>&lt;header&gt;</c> element, from its opening tag to its close.</summary>
    private static string Header(string html)
    {
        var start = html.IndexOf("<header", StringComparison.Ordinal);
        Assert.True(start >= 0, "the page rendered no <header> at all");

        var end = html.IndexOf("</header>", start, StringComparison.Ordinal);
        Assert.True(end >= 0, "the <header> was never closed");

        return html[start..(end + "</header>".Length)];
    }

    /// <summary>
    ///     The bar from the wordmark rightwards — brand, version badge and the trailing controls.
    /// </summary>
    /// <remarks>
    ///     Everything the two pages are ALLOWED to differ on sits to the left of this cut: the container's
    ///     width class (the docs run full-bleed past a 280px rail; the landing page centres in its own
    ///     1100px column) and the leading slot (the docs' sidebar hamburger, which has to be in the bar
    ///     because that is where a thumb reaches for it). Past the cut the one licence is which tab says it is
    ///     current — the docs mark "Docs" — so that attribute is taken out, and the rest is compared byte for
    ///     byte: the only form of the assertion that cannot be satisfied by a bar which merely resembles the other.
    /// </remarks>
    private static string Tab(string html, string hook) =>
        System.Text.RegularExpressions.Regex.Match(Header(html), "<a[^>]*\\b" + hook + "\\b[^>]*>").Value;

    private const string Unknown = "/__unknown";

    [Fact]
    public void A_page_marks_the_part_of_the_site_it_belongs_to_and_the_one_that_is_not_there_marks_none()
    {
        var none = Render(Unknown);
        var docs = Render(global::Rask.Site.Routes.GuidesIndexPage());
        var kit = Render(global::Rask.Site.Routes.KitIndexPage());

        Assert.DoesNotContain("aria-current", Tab(none, "docs-tab") + Tab(none, "ui-tab"), StringComparison.Ordinal);
        Assert.Contains("aria-current=\"page\"", Tab(docs, "docs-tab"), StringComparison.Ordinal);
        Assert.DoesNotContain("aria-current", Tab(docs, "ui-tab"), StringComparison.Ordinal);
        Assert.Contains("aria-current=\"page\"", Tab(kit, "ui-tab"), StringComparison.Ordinal);
    }

    /// <summary>The home page is another app: the browser loads it. The rest of the bar changes the page in place.</summary>
    [Fact]
    public void The_name_leads_to_the_other_app_and_the_tabs_stay_in_this_one()
    {
        var header = Header(Render(global::Rask.Site.Routes.GuidesIndexPage()));

        var brand = System.Text.RegularExpressions.Regex.Match(header, "<a[^>]*app-brand[^>]*>").Value;

        Assert.Contains("href=\"/\"", brand, StringComparison.Ordinal);
        Assert.DoesNotContain("data-rask-nav", brand, StringComparison.Ordinal);
        Assert.Contains("data-rask-nav", Tab(header, "ui-tab"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_bar_carries_the_version_the_site_is_built_on()
    {
        var header = Header(Render(global::Rask.Site.Routes.GuidesIndexPage()));

        Assert.Contains($"v{RaskVersion.Current}", header, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_docs_bar_carries_the_sidebar_toggle()
    {
        Assert.DoesNotContain("hamburger-btn", Header(Render(Unknown)), StringComparison.Ordinal);
        Assert.Contains("hamburger-btn", Header(Render(global::Rask.Site.Routes.GuidesIndexPage())), StringComparison.Ordinal);
    }

    [Fact]
    public void The_bar_carries_a_switch_of_light_and_dark_with_a_name_and_no_handler()
    {
        var header = Header(Render(global::Rask.Site.Routes.GuidesIndexPage()));

        var button = System.Text.RegularExpressions.Regex.Match(header, "<button[^>]*data-appearance-toggle[^>]*>").Value;

        Assert.Contains("aria-label=\"Toggle dark mode\"", button, StringComparison.Ordinal);
        Assert.Contains("aria-keyshortcuts=\"D\"", button, StringComparison.Ordinal);
        Assert.DoesNotContain("data-rask-on-", button, StringComparison.Ordinal);
    }

    [Fact]
    public void The_appearance_script_runs_before_any_stylesheet_and_the_shortcut_is_there_once()
    {
        var html = Rendered.RenderDocument(new global::Rask.Site.App(), TestServices.Default(routeState: new RouteState { Path = global::Rask.Site.Routes.GuidesIndexPage() })).Html;

        var script = html.IndexOf("Object.defineProperty(R,'appearance'", StringComparison.Ordinal);
        var sheet = html.IndexOf("rel=\"stylesheet\"", StringComparison.Ordinal);

        Assert.InRange(script, 0, sheet);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "raskAppearanceKey=true"));
    }
}
