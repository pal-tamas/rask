using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The marketing landing page at the site root, published and served from a plain static
///     host (<see cref="WasmExampleAppFixture" />) — the GitHub Pages front door. The whole page is rendered
///     by a Rask WASM app, so the journey proves the framework renders a full document shell, that the
///     live counter and install tabs are genuine stateful Rask components (click → diff → re-render), and
///     that the docs link points at the nested sub-app.
/// </summary>
public sealed partial class SiteExampleTests
{
    private readonly WasmExampleAppFixture _app;
    private readonly PlaywrightFixture _pw;

    public SiteExampleTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    {
        _app = app;
        _pw = pw;
    }

    /// <summary>
    ///     Taking the page over must not move anything on it.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This is the flicker (#1058), pinned as a measurement rather than a description. The page's
    ///         three faces used to arrive from a font CDN through the standard non-blocking pattern —
    ///         <c>&lt;link media="print" onload="this.media='all'"&gt;</c> — and that pattern is quietly
    ///         incompatible with a full-document morph: the link is a KEYED head asset, so the first WASM
    ///         frame reconciled <c>media</c> back to the rendered "print", un-applied the faces, reflowed
    ///         the document to fallback metrics, and reflowed back when the onload re-fired. Measured on
    ///         rask.sh: 5757px → 5705px → 5757px of document height, the <c>&lt;h1&gt;</c> line box
    ///         56px → 61px. It repeated on every cross-route navigation, because every one of those is
    ///         another full morph.
    ///     </para>
    ///     <para>
    ///         Height, and the <c>&lt;h1&gt;</c>'s own box, before and after the runtime takes over. Both
    ///         are text metrics: if a face swaps at hydration they move, and any tolerance wide enough to
    ///         pass that is wide enough to be worthless. A page whose own content changed at hydration
    ///         would fail here too, which is correct — that is also a flicker.
    ///     </para>
    /// </remarks>
    [Theory]
    // The front door, and the docs — the reflow was reported on both, and it would be: every
    // prerendered page is taken over by the same morph, so any page-shaped assumption here is one
    // page's luck. The docs page is also the one a reader lands on most often from outside.
    [InlineData("/", "Touch the app.")]
    [InlineData("/docs/index.html", "Guides")]
    // A guide, because its chrome — the "On this page" rail beside the article — is SCOPED CSS, which the
    // two pages above do not use. The prerender companion did not carry an app's scoped stylesheets, so
    // every published page shipped with no data-r-* attributes and no bundle <link>: the rail sat under the
    // article, each paragraph was a line shorter, and the page grew 4423px to 4711px at takeover — reported
    // as a flicker on refresh. See Published_pages_carry_their_scoped_styles_before_the_runtime_boots.
    [InlineData("/docs/guides/getting-started/index.html", "Getting started")]
    public async Task Hydration_does_not_reflow_the_page(string path, string headline)
    {
        var context = await _pw.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _app.BaseUrl });
        var page = await context.NewPageAsync();
        await SlowMachine.ApplyAsync(page);
        try
        {
            await page.GotoAsync(path);

            // The prerendered document, before the bundle boots. Read after the fonts have settled so
            // this is the steady state being compared, not a frame mid-load.
            await Expect(page.Locator("h1")).ToContainTextAsync(headline);
            await page.EvaluateAsync("() => document.fonts.ready");
            var before = await Measure(page);

            await Expect(page.Locator("body[data-rask-root='wasm']"))
                .ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = 60_000 });
            await Expect(page.Locator("html[data-rask-prerendered]")).ToHaveCountAsync(0);
            await page.WaitForTimeoutAsync(1_000);
            var after = await Measure(page);

            Assert.Equal(before, after);
        }
        finally
        {
            await context.CloseAsync();
        }

        static async Task<string> Measure(IPage page) => await page.EvaluateAsync<string>(
            @"() => {
                const h1 = document.querySelector('h1').getBoundingClientRect();
                return [
                    'doc=' + Math.round(document.body.getBoundingClientRect().height),
                    'h1=' + Math.round(h1.height) + 'x' + Math.round(h1.width),
                    'face=' + getComputedStyle(document.querySelector('h1')).fontFamily.split(',')[0]
                ].join(' ');
            }");
    }

    /// <summary>
    ///     A published page arrives with its scoped styles already applicable: the scope attributes on its
    ///     elements AND the bundle that styles them, in the bytes the host serves.
    /// </summary>
    /// <remarks>
    ///     Read over HTTP rather than in a browser, because the runtime puts both on at takeover and a DOM
    ///     read races it. The prerender renders in a companion project compiled from the app's sources, and
    ///     the scoped-CSS generator registers nothing unless that companion is handed the <c>.css</c> files —
    ///     with an empty registry the render stamps no <c>data-r-*</c> and writes no <c>rsk-css</c> link, and
    ///     163 of the site's pages painted their scoped chrome unstyled until WASM booted.
    /// </remarks>
    [Theory]
    [InlineData("/docs/guides/getting-started/index.html")]
    // A page whose DEMOS carry scoped CSS (ScopedRed/ScopedBlue), not only its chrome. This was the data-grid page,
    // whose only scoped stylesheet was CodeSample's own — gone since CodeSample went to utilities (#1101),
    // which left that page with nothing to scope and this assertion with nothing to find.
    [InlineData("/docs/guides/js-interop/index.html")]
    // A guide that is code from top to bottom: "An aggregate, all in one".
    [InlineData("/docs/guides/aggregate/index.html")]
    public async Task Published_pages_carry_their_scoped_styles_before_the_runtime_boots(string path)
    {
        using var http = new HttpClient { BaseAddress = new Uri(_app.BaseUrl) };

        var page = await http.GetStringAsync(path, TestContext.Current.CancellationToken);

        Assert.Matches("<link rel=\"stylesheet\" href=\"[^\"]*/_rask/a/[0-9a-f]+\\.css\" data-rask-key=\"rsk-css\">", page);
        Assert.Matches(" data-r-[0-9a-f]{8}", page);
    }

    /// <summary>
    ///     The faces are served from this origin, and nothing defers a stylesheet to get them.
    /// </summary>
    /// <remarks>
    ///     The companion to <see cref="Hydration_does_not_reflow_the_page" />: that one measures the symptom,
    ///     this one pins the cause out of existence. A reintroduced CDN <c>&lt;link&gt;</c> — or any
    ///     <c>media="print"</c> stylesheet flipped by an onload — brings the reflow back with it.
    /// </remarks>
    [Fact]
    public async Task Fonts_are_self_hosted_and_preloaded()
    {
        var context = await _pw.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _app.BaseUrl });
        var page = await context.NewPageAsync();
        await SlowMachine.ApplyAsync(page);
        try
        {
            await page.GotoAsync("/docs/");

            await Expect(page.Locator("head link[href*='fonts.googleapis.com']")).ToHaveCountAsync(0);
            await Expect(page.Locator("head link[href*='fonts.gstatic.com']")).ToHaveCountAsync(0);
            await Expect(page.Locator("head link[rel='stylesheet'][media='print']")).ToHaveCountAsync(0);

            // Preloaded, and `crossorigin` with them: a font is fetched in CORS mode even same-origin,
            // so a preload without it is a second unshared request and the preload buys nothing.
            await Expect(page.Locator("head link[rel='preload'][as='font'][crossorigin]")).ToHaveCountAsync(3);

            await page.EvaluateAsync("() => document.fonts.ready");
            var loaded = await page.EvaluateAsync<string[]>(
                "() => Array.from(document.fonts).filter(f => f.status === 'loaded').map(f => f.family)");
            Assert.Contains("Inter", loaded);
            Assert.Contains("Space Grotesk", loaded);
            Assert.Contains("JetBrains Mono", loaded);
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    /// <summary>
    ///     Clicking "Docs" navigates in this tab, in this document — no reload, no second tab.
    /// </summary>
    /// <remarks>
    ///     It opened a new tab. NavItem stamped <c>target="_blank"</c> on every entry including the
    ///     internal one, so the front door's own Docs link cold-booted the entire WASM app again. The
    ///     proof that it is now an SPA commit is a value set on <c>window</c> before the click surviving
    ///     it: a document navigation of any kind takes that with it. (#1058)
    /// </remarks>
    [Fact]
    public async Task A_tab_of_the_bar_navigates_in_place_without_reloading_the_app()
    {
        var context = await _pw.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _app.BaseUrl });
        var page = await context.NewPageAsync();
        await SlowMachine.ApplyAsync(page);
        try
        {
            await page.GotoAsync("/docs/");
            await Expect(page.Locator("body[data-rask-root='wasm']"))
                .ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = 60_000 });

            await page.EvaluateAsync("() => { window.__spaWitness = 'alive'; }");
            var tabsBefore = context.Pages.Count;

            await page.Locator("header a.ui-tab").ClickAsync();

            await Expect(page.Locator("main h1")).ToContainTextAsync("Rask.Ui");
            // The URL GitHub Pages serves: the link carries the trailing slash so a
            // crawler following it is not redirected (#1057), and the in-place navigation keeps it.
            Assert.EndsWith("/ui/components/", page.Url, StringComparison.Ordinal);
            Assert.Equal(tabsBefore, context.Pages.Count);
            Assert.Equal("alive", await page.EvaluateAsync<string?>("() => window.__spaWitness"));
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Fact]
    public async Task Hydration_morphs_the_body_rather_than_replacing_it()
    {
        // The published site painted one COMPLETELY UNSTYLED frame as the prerendered document handed
        // over to the runtime -- UA serif on a transparent ground, at 13x the document height. Sampled
        // through the handover it lasted ~19ms on a warm local static server, and proportionally longer
        // on a cold cache or a slower device, which is where it was actually noticed.
        //
        // The cause was one whitespace text node. A prerendered page is served with `</head>\n<body>`,
        // and per the HTML parser's "after head" insertion mode that newline lands in <html> -- so the
        // live <html> had [HEAD, #text, BODY] while the runtime's full-frame payload had [HEAD, BODY].
        // The morph pairs children positionally, so #text met BODY, the node names differed, and the
        // body was REPLACED. A freshly created <body> has no resolved style yet.
        //
        // Asserted by COUNTING BODY REMOVALS from a MutationObserver installed before any page script,
        // because the symptom is a single frame: an assertion that merely samples styles has to catch
        // it mid-flight, and one that waits for an <h1> proves nothing at all -- the prerendered HTML
        // already has one, so it reports a clean boot it never observed.
        var context = await _pw.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _app.BaseUrl });
        var page = await context.NewPageAsync();
        await SlowMachine.ApplyAsync(page);
        try
        {
            await page.AddInitScriptAsync("""
                (function attach() {
                    if (!document.documentElement) { requestAnimationFrame(attach); return; }
                    window.__raskBodyReplaced = 0;
                    new MutationObserver(function (records) {
                        for (const r of records) {
                            for (const n of r.removedNodes) {
                                if (n.nodeName === 'BODY') window.__raskBodyReplaced++;
                            }
                        }
                    }).observe(document.documentElement, { childList: true });
                })();
                """);

            await page.GotoAsync("/docs/");

            // Hydrated: the prerender marker is cleared by the runtime on its first frame.
            await Expect(page.Locator("html[data-rask-prerendered]"))
                .ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = 60_000 });

            // The observer has to have been installed, or a zero below would mean nothing.
            Assert.NotNull(await page.EvaluateAsync<int?>("() => window.__raskBodyReplaced"));
            Assert.Equal(0, await page.EvaluateAsync<int>("() => window.__raskBodyReplaced"));

            // And the page is styled, which is the thing the reader actually noticed. A replaced body
            // resolves to the UA default -- a transparent background.
            var background = await page.EvaluateAsync<string>(
                "() => getComputedStyle(document.body).backgroundColor");
            Assert.NotEqual("rgba(0, 0, 0, 0)", background);
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Fact]
    public async Task Hydration_changes_neither_the_toolbar_tint_the_printed_path_nor_the_body_class()
    {
        // Three one-frame changes survived #1049 and read to a visitor as "a little flickering":
        //   * <meta name="theme-color"> went #7c3aed -> #512BD4 -> #7c3aed in ~25ms: the manifest injector
        //     overwrote the page's tag and the next head morph restored it. That is browser CHROME (Safari's
        //     tab bar, Chrome-on-Android's address bar), so no page screenshot can see it; every value the
        //     tag ever holds is recorded instead.
        //   * the "path:" badge said /docs in the prerender and /docs/ once hydrated, because the page is
        //     served at the directory URL and the prerender seeded the route's bare spelling. THE BADGE IS
        //     GONE — the docs wear the landing page's bar now, and it carries no route readout — so what
        //     was the flicker's only visible surface is asserted ABSENT rather than stable. Kept as a leg
        //     rather than deleted: the prerender still seeds a different spelling than the runtime settles
        //     on, and a readout put back into the chrome brings the flicker back with it. PathDisplay
        //     itself survives as https://rask.sh/docs/guides/routing/'s worked example, and SiteHeaderTests holds it out of the
        //     bar.
        //   * <body class> arrived only with the runtime's first frame; the published page kept the shell's tag.
        //
        // Loaded at /docs/, the URL a reader lands on (GitHub Pages 301s /docs to it), not /docs/index.html.
        var context = await _pw.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _app.BaseUrl });
        var page = await context.NewPageAsync();
        await SlowMachine.ApplyAsync(page);
        try
        {
            await page.AddInitScriptAsync("""
                (function () {
                    const h = window.__raskHandover = { tints: [], path: null, bodyClass: null };
                    const tint = () => [...document.querySelectorAll('meta[name="theme-color"]')]
                        .map(m => m.content + '|' + m.media).join(',');
                    const note = () => {
                        const t = tint();
                        if (h.tints[h.tints.length - 1] !== t) h.tints.push(t);
                    };
                    new MutationObserver(note).observe(document, {
                        subtree: true, childList: true, attributes: true, attributeFilter: ['content', 'media', 'name'],
                    });
                    document.addEventListener('DOMContentLoaded', () => {
                        note();
                        const badge = [...document.querySelectorAll('span')].find(s => s.textContent.startsWith('path: '));
                        h.path = badge ? badge.querySelector('code').textContent : '(no badge)';
                        h.bodyClass = document.body.getAttribute('class');
                    });
                })();
                """);

            await page.GotoAsync("/docs/");

            await Expect(page.Locator("body[data-rask-root='wasm']"))
                .ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = 60_000 });
            await Expect(page.Locator("html[data-rask-prerendered]")).ToHaveCountAsync(0);
            // The manifest is applied AFTER the first render; wait for it rather than for a clock.
            await Expect(page.Locator("link[rel='manifest']")).ToHaveCountAsync(1);
            await page.WaitForTimeoutAsync(500);

            var tints = await page.EvaluateAsync<string[]>("() => window.__raskHandover.tints.filter(t => t !== '')");
            Assert.True(tints.Length == 1, $"theme-color changed during boot: {string.Join(" -> ", tints)}");

            // Read back exactly the way the init script read it — startsWith on a span's own text, not a
            // :has-text selector, which would also match any guide whose prose or code sample happens to
            // contain "path: ".
            const string findBadge =
                "() => { const b = [...document.querySelectorAll('span')]"
                + ".find(s => s.textContent.startsWith('path: ')); "
                + "return b ? b.querySelector('code').textContent : '(no badge)'; }";

            var prerenderedPath = await page.EvaluateAsync<string>("() => window.__raskHandover.path");
            Assert.Equal("(no badge)", prerenderedPath);
            Assert.Equal(prerenderedPath, await page.EvaluateAsync<string>(findBadge));

            var prerenderedBodyClass = await page.EvaluateAsync<string?>("() => window.__raskHandover.bodyClass");
            Assert.False(string.IsNullOrEmpty(prerenderedBodyClass), "the prerendered <body> carries no class");
            Assert.Equal(prerenderedBodyClass, await page.EvaluateAsync<string?>("() => document.body.getAttribute('class')"));
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Fact]
    public async Task The_publish_hands_crawlers_and_assistants_the_files_the_web_is_told_about()
    {
        // All of this is written by the PUBLISH, which is the one thing no unit test runs: llms.txt and the
        // Markdown twins by Program.cs during the prerender run, the head and sitemap.xml by the prerender
        // pass. Unit tests generate the same text and render the same head; only the published bundle proves
        // the files exist at the URLs the index, the <link rel="alternate"> and the sitemap point at.
        using var http = new HttpClient { BaseAddress = new Uri(_app.BaseUrl) };

        var index = await http.GetStringAsync("/llms.txt", TestContext.Current.CancellationToken);
        Assert.StartsWith("# Rask\n", index, StringComparison.Ordinal);
        Assert.Contains("(https://rask.sh/docs/guides/outbox.md): ", index, StringComparison.Ordinal);

        // The twin the index names is the doc itself, with its demo markers gone.
        var twin = await http.GetStringAsync("/docs/guides/outbox.md", TestContext.Current.CancellationToken);
        Assert.StartsWith("# Events", twin, StringComparison.Ordinal);
        Assert.DoesNotContain("<!-- demo:", twin, StringComparison.Ordinal);

        var full = await http.GetStringAsync("/llms-full.txt", TestContext.Current.CancellationToken);
        Assert.Contains("\nSource: https://rask.sh/docs/guides/getting-started/\n", full, StringComparison.Ordinal);

        // The prerendered guide carries its graph and advertises its twin.
        var guide = await http.GetStringAsync("/docs/guides/outbox/index.html", TestContext.Current.CancellationToken);
        // Written as ld&#x2B;json — the encoder escapes '+' in an attribute, and a parser decodes it.
        Assert.Matches("type=\"application/ld(\\+|&#x2B;)json\"", guide);
        Assert.Contains("\"@type\":\"TechArticle\"", guide, StringComparison.Ordinal);
        Assert.Contains("\"@type\":\"BreadcrumbList\"", guide, StringComparison.Ordinal);
        Assert.Contains("href=\"https://rask.sh/docs/guides/outbox.md\"", guide, StringComparison.Ordinal);

        // And the sitemap dates it — read back off the page's article:modified_time, which the build took
        // from git. No <lastmod> here would mean the history target, the page or the pass lost it.
        var sitemap = await http.GetStringAsync("/sitemap.xml", TestContext.Current.CancellationToken);
        Assert.Contains("<loc>https://rask.sh/docs/guides/outbox/</loc><lastmod>", sitemap, StringComparison.Ordinal);

        // The home page is another app's, with a sitemap of its own; robots.txt names both.
        var robots = await http.GetStringAsync("/robots.txt", TestContext.Current.CancellationToken);
        Assert.Contains("Sitemap: https://rask.sh/sitemap.xml\n", robots, StringComparison.Ordinal);
        Assert.Contains("Sitemap: https://rask.sh/sitemap-home.xml\n", robots, StringComparison.Ordinal);
        var home = await http.GetStringAsync("/sitemap-home.xml", TestContext.Current.CancellationToken);
        Assert.Contains("<loc>https://rask.sh/</loc>", home, StringComparison.Ordinal);
        Assert.DoesNotContain("/todos", home, StringComparison.Ordinal);

        // The social card every page's og:image names is actually in the bundle, as a PNG.
        using var card = await http.GetAsync("/img/og-card.png", TestContext.Current.CancellationToken);
        Assert.True(card.IsSuccessStatusCode, $"/img/og-card.png answered {(int)card.StatusCode}");
        Assert.Equal("image/png", card.Content.Headers.ContentType?.MediaType);
        Assert.Contains("property=\"og:image\" content=\"https://rask.sh/img/og-card.png\"", guide, StringComparison.Ordinal);
    }

    /// <remarks>
    ///     The elements guide's attribute-order demo linked to <c>/tags</c>, a route that left with the old tags page,
    ///     so its live result was a link to "Page not found". Every page the publish prerendered is read back off disk
    ///     and every root-relative link in it has to name a page or a file the same bundle carries.
    /// </remarks>
    [Fact]
    public void Every_link_a_published_page_makes_lands_on_a_page_the_bundle_carries()
    {
        var wwwroot = _app.PublishedWwwroot;
        var pages = Directory.EnumerateFiles(wwwroot, "index.html", SearchOption.AllDirectories)
            .Where(p => !Path.GetRelativePath(wwwroot, p).StartsWith('_'))
            .ToList();

        var broken = pages
            .SelectMany(p => LinkHref().Matches(File.ReadAllText(p))
                .Select(m => (Page: "/" + Path.GetRelativePath(wwwroot, Path.GetDirectoryName(p)!).Replace('\\', '/'),
                    Href: System.Net.WebUtility.HtmlDecode(m.Groups[1].Value))))
            .Where(link => !link.Href.StartsWith("//", StringComparison.Ordinal)
                && !Lands(wwwroot, link.Href))
            .Select(link => $"{link.Page} -> {link.Href}")
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.True(pages.Count > 100, $"only {pages.Count} prerendered pages were found under {wwwroot}.");
        Assert.True(broken.Count == 0, "links to nothing:\n" + string.Join('\n', broken));
    }

    private static bool Lands(string wwwroot, string href)
    {
        var path = href.Split('#', '?')[0].TrimStart('/');
        var full = Path.Combine(wwwroot, path);
        return path.Length == 0 || File.Exists(full) || File.Exists(Path.Combine(full, "index.html"));
    }

    // An anchor's root-relative href; a stylesheet, a script or an icon is not a link a reader follows.
    [GeneratedRegex("<a\\s[^>]*?href=\"(/[^\"]*)\"", RegexOptions.CultureInvariant)]
    private static partial Regex LinkHref();

    [Theory]
    [InlineData("/")]
    [InlineData("/docs/guides/elements/index.html")]
    public async Task A_published_page_carries_no_comment(string path)
    {
        // Two sources of comments nobody reads, both paid for in every visit's bytes: the boot shell's <head>
        // notes (dropped when a page is spliced into it) and a doc's editor note (elements.md explains its MDN
        // link table in one; dropped by the guide renderer). A comment shown as code is &lt;!-- and passes.
        using var http = new HttpClient { BaseAddress = new Uri(_app.BaseUrl) };

        var page = await http.GetStringAsync(path, TestContext.Current.CancellationToken);

        Assert.DoesNotContain("<!--", page, StringComparison.Ordinal);
    }
}
