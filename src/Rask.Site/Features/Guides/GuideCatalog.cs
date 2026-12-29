using System.Collections.Immutable;

namespace Rask.Site.Features;

public static class GuideCatalog
{
    /// <summary>Every guide: the ones of <c>docs/</c>, named here, and the ones written in the comments of <c>src/</c>, which name themselves.</summary>
    public static readonly ImmutableArray<GuideEntry> All = WithPagesOfCode(
    [
        // ---- Start here ----

        // ---- Tutorial ----

        // ---- Data ----
        new("query", "Queries and commands", "A component's reads and writes as members: keyed, cached, read again when the data moves.", "Data")
        {
            SearchTitle = "TanStack Query-style data caching for C#",
            Description = "A TanStack Query-style cache for C# components: request dedup, staleness, background refetch, keys, invalidation and commands.",
        },

        // ---- Auth ----

        // ---- Backend services ----

        // ---- Realtime ----

        // ---- Frontend ----
        new("ui-kit", "UI kit", "The components the framework's own surfaces are drawn with.", "Frontend")
        {
            SearchTitle = "Flux UI components as typed C# components",
            Description = "Flux UI's components as typed C# components, no npm or Tailwind config: accessible menus, modals, a sortable paged table, a sidebar layout, dark mode.",
        },

        // ---- Deploy & operate ----
        // No "generate": that command was removed, and a card naming a verb the CLI does not have
        // is the first thing a reader types. The list is the commands `rask --help` prints.

        // ---- Browser & devices ----


        // ---- Advanced ----

        // ---- Contributing & internals ----
    ]);

    public static readonly string[] GroupOrder =
        ["Start here", "Tutorial", "Data", "Auth", "Backend services", "Realtime", "Frontend", "Forms",
         "Languages", "Command line", "Deploy & operate", "Testing", "Browser & devices", "Advanced", "Contributing & internals"];

    /// <summary>The catalog entry for a slug, or <c>null</c> when no guide has that name.</summary>
    /// <remarks>
    ///     A guide's head is built from the whole entry — its search title, its description, its group — so
    ///     the page asks for the entry once rather than for each field by slug. An unknown slug is not in the
    ///     sitemap and is not prerendered, so it only ever reaches a visitor who typed it.
    /// </remarks>
    /// <summary>
    ///     Slugs a guide used to answer at, and the slug it answers at now. A crawler and every link elsewhere still
    ///     hold the old URL, so it keeps rendering the guide — with its canonical naming the new one, which is also
    ///     what keeps the old URL out of the sitemap.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Moved { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // Subscriptions were deleted with the old browser wire: a page stays current through a query's reload events.
        ["broadcast"] = "query",
        ["subscriptions"] = "query",
        // IBackgroundSync left Rask.Wasm: a sync is registered through MDN's SyncManager in Rask.Web, which the PWA guide shows.
        ["background-sync"] = "pwa",
        // The sharing model folded into the overview, and the capability matrix became the reference's first table.
        ["browser-apis-sharing"] = "browser-apis",
        ["browser-capabilities"] = "browser-apis",
        // The data grid and the tree left the kit; a list of rows is the kit guide's table and pager now.
        ["aot"] = "wasm",
        ["authentication-cookie"] = "authentication",
        ["js-interop-runtime"] = "element-refs",
        ["browser-apis-reference"] = "browser-apis",
        ["webrtc"] = "browser-apis",
        ["roadmap"] = "getting-started",
        ["one-person-framework"] = "getting-started",
        ["cheatsheet"] = "cli",
        ["recipes"] = "00-overview",
        ["best-practices"] = "building-components",
        ["composition"] = "building-components",
        ["forms-validation"] = "form-rules",
        ["forms-advanced"] = "form-binding",
        ["building-form-controls"] = "form-controls",
        ["composition-callbacks-context"] = "callbacks",
        ["composition-lists"] = "long-lists",
        ["data-grid"] = "ui-kit",
        ["tree"] = "ui-kit",
        // Rask's own HTTP API layer (Api classes, the generated client) is gone: endpoints are plain ASP.NET.
        ["api-endpoints"] = "http-endpoints",
        ["aggregate"] = "domain",
        ["data-access"] = "data",
        ["cqrs"] = "outbox",
        ["upgrading"] = "installation",
        ["upgrading-to-domain"] = "domain",
        ["migration-from-blazor"] = "getting-started",
    };

    /// <summary>
    ///     Slugs whose page is gone, and where its subject is now: another guide's slug, or a file in the repository for the
    ///     texts of whoever changes Rask itself. The old address says so with a link (<see cref="GuideChrome" />).
    /// </summary>
    public static IReadOnlyDictionary<string, string> Elsewhere { get; } = Leading(
        ("contributing/README.md", "development-workflow"),
        ("contributing/testing-gaps.md", "testing-gaps"),
        ("contributing/repository.md", "repo-administration"),
        ("contributing/api-style.md", "api-style"),
        ("contributing/live-rendering.md", "live-rendering"),
        ("contributing/live-rendering-codec.md", "live-rendering-codec"),
        ("contributing/live-rendering-runtime.md", "live-rendering-runtime"),
        ("browser-apis",
            "badge battery bluetooth broadcast-channel clipboard cookies crypto device-motion device-orientation eye-dropper "
            + "file-system-access fullscreen gamepad geolocation hid idle-detector install-prompt intersection-observer "
            + "media-devices media-query media-session media-streams mutation-observer navigator-info network-info "
            + "notifications origin-private-file-system page-visibility performance permissions picture-in-picture printing "
            + "resize-observer screen-info screen-orientation serial share signaling speech-recognition speech-synthesis "
            + "storage storage-estimator usb vibration visual-viewport wake-lock web-locks"),
        ("webpush", "web-push"),
        ("ui-kit",
            "bootstrap bootstrap-buttons bootstrap-cards bootstrap-disclosure bootstrap-feedback bootstrap-forms bootstrap-icons "
            + "bootstrap-layout bootstrap-navigation bootstrap-overlays bootstrap-pickers bootstrap-select bootstrap-toasts "
            + "bootstrap-utilities data-grid-advanced data-grid-server"),
        ("building-components", "blazor-components external-components islands"),
        ("prerendering", "meta"),
        ("migrations", "databases"),
        ("file-storage", "object-storage"),
        ("authentication", "authentication-jwt"),
        ("pwa", "native native-bridge native-devices sync sync-client"),
        ("sqlite", "sqlite-crdt sqlite-crdt-sync"),
        ("getting-started", "playground"),
        ("11-deploy", "09-deploy"));

    private static Dictionary<string, string> Leading(params (string To, string From)[] pages) =>
        pages.SelectMany(static page => page.From.Split(' '), static (page, from) => (from, page.To))
            .ToDictionary(StringComparer.Ordinal);

    /// <summary>The slug a guide answers at now: <paramref name="slug" /> itself, or where it moved to.</summary>
    public static string Resolve(string slug) => Moved.TryGetValue(slug, out var moved) ? moved : slug;

    public static GuideEntry? Find(string slug) =>
        All.FirstOrDefault(g => string.Equals(g.Slug, slug, StringComparison.Ordinal));

    public static string TitleFor(string slug) => Find(slug)?.Title ?? slug;

    // The doc's path under docs/, for the "edit on GitHub" link. Subfolder guides carry it explicitly
    // (the slug is only the bare leaf); top-level guides default to "{slug}.md".
    public static string SourcePath(string slug)
    {
        return Find(slug)?.Source ?? $"{slug}.md";
    }

    /// <summary>The file a guide is written in, from the repository's root: a type's, or a doc's.</summary>
    public static string RepositoryPath(string slug) => Find(slug)?.CodeFile ?? "docs/" + SourcePath(slug);

    // Each page of the code at the place in its group it asks for (1 is the first).
    private static ImmutableArray<GuideEntry> WithPagesOfCode(List<GuideEntry> guides)
    {
        foreach (var (order, page) in CodePages.All.OrderBy(static page => page.Order))
        {
            var group = guides.Index().Where(guide => string.Equals(guide.Item.Group, page.Group, StringComparison.Ordinal))
                .Select(static guide => guide.Index).ToList();
            guides.Insert(order <= group.Count ? group[order - 1] : group.LastOrDefault(guides.Count - 1) + 1, page);
        }

        return [.. guides];
    }

    // Reads the verbatim markdown for a guide. Every docs/**/*.md is embedded as raskdoc/{leaf}.md (see
    // the EmbeddedResource glob in Rask.Site.csproj) and every page of the code as raskdoc/{address}.md
    // (DocPages.targets), so the slug — the bare leaf — is the key.
    // Returns null for an unknown slug, so GuidePage can render a not-found state instead of a blank page.
    public static string? ReadMarkdown(string slug)
    {
        var asm = typeof(GuideCatalog).Assembly;
        using var stream = asm.GetManifestResourceStream($"raskdoc/{slug}.md");
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
