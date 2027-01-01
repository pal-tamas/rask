using Rask.Core.Components;
using Rask.Core.Live;
using Rask.Core.Routing;

namespace Rask.Site;

/// <summary>The docs' menu: the guides in the order they are read, then the examples, and the filter over both.</summary>
public sealed partial class DocsNav : Component
{
    // MatchPrefix: optional section prefix for parameterised links. When set, the
    // sidebar entry stays highlighted for any URL under that prefix (e.g. switching
    // /realtime/BTC ↔ /realtime/ETH keeps "Live ticker" active). Null means
    // exact-match only.
    private static readonly (RouteUrl Path, string Label, Ui.IconName Icon, string Group, string? MatchPrefix)[] Links =
    [
        // Paths are type-safe, generator-emitted route URLs (Routes.*) — RouteUrl converts
        // implicitly to the string Path slot, so a renamed/removed [Route] is a compile error here, not a
        // dead link. MatchPrefix stays a bare string (it is a URL prefix, not a whole route).
        (Routes.TodosPage(), "Todos", Ui.IconName.CheckCircle, "Apps", null),
        // One row for all thirteen PWA and device-capability demos, whose old addresses PwaPage still answers.
        (Routes.PwaPage(), "PWA & device APIs", Ui.IconName.DevicePhoneMobile, "PWA", null),
        // The kit's own docs are the UI tab, one page per component; the docs keep a link to it.
        (Routes.KitIndexPage(), "All UI components", Ui.IconName.Swatch, "UI kit", null)
        // Many example pages are now folded into their guides as inline live demos: HttpClient+DI /
        // upload / download → HTTP & files (https://rask.sh/docs/guides/http-and-files/); typed browser-API wrappers → Browser
        // APIs (https://rask.sh/docs/guides/browser-apis/); Events + Toast messages → Composition (https://rask.sh/docs/guides/building-components/); the
        // User & auth → Authentication (https://rask.sh/docs/guides/authentication/); User components → Getting started
        // (https://rask.sh/docs/guides/getting-started/); Live ticker → Lifecycle (https://rask.sh/docs/guides/lifecycle/); Master-detail →
        // Composition (https://rask.sh/docs/guides/building-components/ keyed lists). See DemoRegistry.
    ];

    private const string FilterWords = "Filter guides & examples…";

    // The groups that stand open (keyed by section + group): the guides, and every one whose page has been read. What a reader folds is the browser's.
    private readonly HashSet<string> _openGroups = new(StringComparer.Ordinal);

    // Typing in the filter is the browser's alone (wwwroot/docs-nav.js).
    protected override Component? HeadAssets => Script.Src($"{LiveOptions.PathBase}/docs-nav.js?v={Uri.EscapeDataString(SiteIdentity.Version)}").Defer(true);

    /// <summary>The address of the page being read, whose group stands open.</summary>
    public required string Path { get; set; }

    protected override Component? Render() =>
    [
        // The filter holds its place and the list below it scrolls: the sidebar itself does not.
        // Ui.SidebarSearch is a field only with a handler of the app's; this one is the script's.
        Ui.Input.Value("")
            .Filled
            .Type(InputType.Search)
            .Icon(Ui.IconName.MagnifyingGlass)
            .Placeholder(FilterWords)
            .Class("side-nav-search shrink-0")
            .Attributes(("data-ui-sidebar-search", null), ("aria-label", FilterWords)),
        Ui.SidebarNav
            .Class("side-nav-scroll min-h-0 flex-1 overflow-y-auto overscroll-contain")[
            BuildSections()
        ]
    ];

    // Guides-first: the narrative guides are the primary spine (top of the sidebar, groups expanded by
    // default via OpenGuideGroups), followed by the interactive Examples (the framework/core showcase
    // plus any host-contributed entries, e.g. the WASM PWA examples) and the Bootstrap-component
    // showcase — both demoted below the guides and collapsed until visited.
    private static IEnumerable<(string Section, IEnumerable<(RouteUrl Path, string Label, Ui.IconName Icon, string Group, string? MatchPrefix)> Links)> Sections()
    {
        yield return ("Guides", GuidesNav());
        yield return ("Examples", Links);
    }

    // The Guides section mirrors the GuideCatalog in the order the guides are read, led by the index.
    private static IEnumerable<(RouteUrl Path, string Label, Ui.IconName Icon, string Group, string? MatchPrefix)> GuidesNav()
    {
        yield return (Routes.GuidesIndexPage(), "All guides", Ui.IconName.BookOpen, "Overview", null);
        foreach (var g in Rask.Site.GuideChrome.ReadingOrder())
        {
            yield return (Routes.GuidePage(g.Slug), g.Title, g.Icon, g.Group, null);
        }
    }

    private IEnumerable<Component> BuildSections()
    {
        OpenGuideGroups();
        OpenActiveGroup();
        foreach (var (section, links) in Sections())
        {
            yield return Ui.SidebarGroup.Key(section).Heading(section).Class("side-nav-section")[
                GroupConsecutive(links).Select(group => GroupBlock(GroupKey(section, group.Group), group.Group, _openGroups.Contains(GroupKey(section, group.Group)), group.Items))];
        }

        yield return Div.Key("none").Hidden(true).Class("side-nav-empty px-3 py-4 text-sm text-zinc-500")["Nothing matches that filter."];
    }

    // One expandable group of the kit's sidebar: a native <details>, so it folds with no round trip. The reader's own
    // folds stay the browser's: C# only says which groups open (the guides, the page being read, a filter). Echoing each
    // toggle back into the render once raced a second click — the first toggle's patch closed the group the reader had
    // just reopened.
    private Component GroupBlock(
        string key, string group, bool open,
        IReadOnlyList<(RouteUrl Path, string Label, Ui.IconName Icon, string Group, string? MatchPrefix)> items) =>
        Ui.SidebarGroup
            .Key(key)
            .Expandable(true)
            .Heading(group)
            .Expanded(open)
            .Class("nav-group")[
            items.Select(i =>
            {
                var item = Ui.SidebarItem
                    .Key(i.Path.ToString())
                    .Href(PageMeta.LinkTo(i.Path))
                    .Icon(i.Icon)
                    .Class("side-nav-link");

                // A section's entry stays current on every page under its prefix, which the router cannot know.
                if (i.MatchPrefix is { } prefix)
                {
                    item = item.Current(IsActive(i.Path, prefix));
                }

                return item[i.Label];
            })
        ];

    private void OpenGuideGroups()
    {
        foreach (var (group, _) in GroupConsecutive(GuidesNav()))
        {
            _openGroups.Add(GroupKey("Guides", group));
        }
    }

    // Expands the group containing the active route so a deep link / back-forward lands with its
    // section open. Leaves any groups the user opened by hand untouched (this only adds).
    private void OpenActiveGroup()
    {
        foreach (var (section, links) in Sections())
        {
            if (links.FirstOrDefault(link => IsActive(link.Path, link.MatchPrefix)) is { Path.Path: not null } active)
            {
                _openGroups.Add(GroupKey(section, active.Group));
                return;
            }
        }
    }

    private static string GroupKey(string section, string group) => $"{section}\u001f{group}";

    // Groups consecutive links by their Group label, preserving the array order (the sidebar shows
    // groups in the order their first item appears, exactly as the flat list was authored).
    private static IEnumerable<(string Group, List<(RouteUrl Path, string Label, Ui.IconName Icon, string Group, string? MatchPrefix)> Items)>
        GroupConsecutive(IEnumerable<(RouteUrl Path, string Label, Ui.IconName Icon, string Group, string? MatchPrefix)> links)
    {
        string? current = null;
        List<(RouteUrl Path, string Label, Ui.IconName Icon, string Group, string? MatchPrefix)>? bucket = null;

        foreach (var link in links)
        {
            if (!string.Equals(link.Group, current, StringComparison.Ordinal))
            {
                if (bucket is not null)
                {
                    yield return (current!, bucket);
                }

                current = link.Group;
                bucket = [];
            }

            bucket!.Add(link);
        }

        if (bucket is not null)
        {
            yield return (current!, bucket);
        }
    }

    private bool IsActive(string href, string? matchPrefix = null)
    {
        if (href is "/")
        {
            return Path is "/" || string.IsNullOrEmpty(Path);
        }

        var trimmed = Path.TrimEnd('/');
        if (string.Equals(trimmed, href, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (matchPrefix is null)
        {
            return false;
        }

        var trimmedPrefix = matchPrefix.TrimEnd('/');
        return string.Equals(trimmed, trimmedPrefix, StringComparison.OrdinalIgnoreCase)
               || trimmed.StartsWith(trimmedPrefix + "/", StringComparison.OrdinalIgnoreCase);
    }
}
