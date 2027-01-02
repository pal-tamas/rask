using Microsoft.AspNetCore.Authorization;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Dashboard.Panels;

namespace Rask.Dashboard.Pages;

/// <summary>
/// The dashboard's shell and the single place access is enforced.
/// <para>
/// <see cref="AuthorizeAttribute" /> sits on the layout, not on each page:
/// <c>RouteAuthorizationGuard</c> evaluates the whole route chain, so one attribute here protects every
/// child — on the initial GET and again on each in-app WebSocket navigation. A page added later is
/// protected by construction rather than by remembering to annotate it.
/// </para>
/// <para>
/// The layout inlines the console's stylesheet via <see cref="HeadAssets" />, and that is the only stylesheet it
/// has: the kit compiled with the console's own layout utilities, as an app's one sheet is. Every page is drawn
/// with Flux's pieces from <c>Rask.Old</c>. Head-asset contributions are collected from every component in the tree
/// and deduplicated by rendered HTML, so the console is styled correctly inside a host that links no
/// stylesheet of its own, without being emitted twice.
/// </para>
/// <para>
/// The console is served as its own application under <c>/_rask</c> rather than as pages inside the host
/// app, so this document is the console's alone — see <c>RaskMountedApp</c>. Leaving it is a browser
/// navigation rather than a live one, which is the point: an operator polling a queue never shares a
/// render session with an end user's page.
/// </para>
/// <para>
/// The chrome is two rows: a breadcrumb bar saying WHAT you are looking at, and a tab bar saying WHICH
/// PART of the console you are in. That split is why the queues are one tab rather than one tab each — a
/// deployment running jobs, outbox and mail used to spend three of its six top-level tabs on them, which
/// made the nav grow with the batteries instead of describing the console.
/// </para>
/// </summary>
[Authorize(Policy = RaskDashboardPolicies.Access)]
[Route("_rask")]
public sealed partial class DashboardLayout(
    IEnumerable<IQueuePanel> queues,
    RouteState route,
    DashboardSecurityState security) : Component
{
    // Enumerated once and kept: IsAvailable asks whether the battery is registered AND mapped in the EF
    // model, and the chrome asks that question for the sidebar and the switcher on every render.
    private IReadOnlyList<IQueuePanel>? _available;

    /// <inheritdoc />
    protected override Component? HeadAssets =>
    [
        Title["Ops"],
        // An operator surface has no business in a search index, even behind a policy.
        Meta.Name("robots").Content("noindex, nofollow"),
        // The `dark` class on <html>, from the operator's stored appearance or the system's, put
        // there before the first paint — so it goes ahead of the sheet.
        AppearanceScript,
        // Raw, because CSS is not HTML: encoding it would break every selector containing > or &.
        // ONE sheet: the console's own, with the kit compiled into it (Styles/dashboard.css) — so a
        // utility a page here writes and a class a kit component writes are ranked by Tailwind, in one
        // build.
        // INLINED here, unlike the apps, and deliberately. The console is mounted into somebody else's host at
        // /_rask, and a <link> would point at a file nothing in that host's wwwroot produced.
        Style[Raw.Value(DashboardStylesheet.Css)],
    ];

    /// <summary>Only the batteries the app actually registered, so the chrome is an honest inventory.</summary>
    private IReadOnlyList<IQueuePanel> Available =>
        _available ??= queues
            .Where(q => q.IsAvailable)
            .OrderBy(q => q.Title, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// The path every queue page hangs off, taken from the generated URL rather than spelled again — so
    /// moving the route moves this with it.
    /// </summary>
    private static string QueuesPrefix
    {
        get
        {
            var sample = Routes.QueuePage("x").Path;
            return sample[..sample.LastIndexOf('/')];
        }
    }

    /// <inheritdoc />
    protected override Component? Render() =>
    [
        // The sections down the side, a header for what belongs to the page being read, the page in what is left.
        Ui.SidebarProvider[
            Ui.Sidebar.Collapsible(Ui.SidebarCollapsible.Icon)[
                Ui.SidebarHeader[
                    Ui.SidebarMenu[
                        Ui.SidebarMenuItem[
                            // The wordmark and the destination are the console's.
                            Ui.SidebarMenuButton.Href(Routes.OverviewPage()).Tooltip("Ops").IsActive(false).Class("font-medium")[Lucide.Gauge, Span["Ops"]]
                        ]
                    ]
                ],
                Ui.SidebarContent[Ui.SidebarGroup[Ui.SidebarGroupContent[Ui.SidebarMenu[Sections()]]]],
                Ui.SidebarRail
            ],
            // The landmark: where a screen reader jumps to, and where focus goes after a navigation.
            Ui.SidebarInset.Class("min-w-0")[
                Header.Class("flex h-12 shrink-0 items-center gap-2 border-b px-4")[
                    Ui.SidebarTrigger.Class("-ml-1"),
                    QueueCrumbs(),
                    Ui.Button.Ghost.Sm.Class("ml-auto").Href("https://rask.sh/docs/")["Docs"]
                ],
                Div.Class("flex flex-1 flex-col gap-4 p-4 md:gap-6 md:p-6")[
                    UnsecuredWarning(),
                    Outlet
                ]
            ]
        ],
        // Where a page's Toast.Success("Evicted …") shows: the console is a mounted app with its own
        // document, so the host places none for it.
        Ui.Toaster
    ];

    // ── Chrome ──────────────────────────────────────────────────────────────────────────────────────

    private IEnumerable<Component> Sections()
    {
        yield return Section(Routes.OverviewPage(), "Overview", Lucide.House, exact: true);

        // One item for every queue. It keeps you on the queue you are already reading and otherwise lands on
        // the first — there is no memory of a previously-viewed queue, and claiming one would be a promise
        // this makes nowhere. A deployment with no queue batteries gets no item at all rather than a dead
        // link.
        if (Available.Count > 0)
        {
            var target = CurrentQueue() ?? Available[0];
            yield return Section(Routes.QueuePage(target.Slug), "Queues", Lucide.ListOrdered, exact: false, prefix: QueuesPrefix);
        }

        yield return Section(Routes.EventsPage(), "Events", Lucide.Zap, exact: false);
        yield return Section(Routes.CachePage(), "Cache", Lucide.Database, exact: false);
        yield return Section(Routes.StoragePage(), "Storage", Lucide.Archive, exact: false);
        yield return Section(Routes.LogsPage(), "Logs", Lucide.FileText, exact: false);
        yield return Section(Routes.SystemPage(), "System", Lucide.Server, exact: false);
    }

    // Stated rather than left to the router: "Queues" is current on every queue's page, whichever one it links to.
    private Component Section(RouteUrl url, string label, LucideIcon icon, bool exact, string? prefix = null) =>
        Ui.SidebarMenuItem.Key(label)[
            Ui.SidebarMenuButton.Href(url).Tooltip(label).IsActive(IsActive(prefix ?? url.Path, exact))[icon, Span[label]]
        ];


    private Component? QueueCrumbs()
    {
        // Only while you are looking at one. Elsewhere the crumb would be asserting a scope the page below
        // it does not actually have.
        if (CurrentQueue() is not { } current)
        {
            return null;
        }

        // The trail says where you are, and its last step is the way to the queues beside this one. Links, so
        // switching is a navigation and nothing round-trips.
        return Ui.Breadcrumb[
            Ui.BreadcrumbList[
                Ui.BreadcrumbItem["Queues"],
                Ui.BreadcrumbSeparator,
                Ui.BreadcrumbItem[
                    Ui.DropdownMenu[
                        Ui.DropdownMenuTrigger[Ui.Button.Ghost.Sm[current.Icon, current.Title, Lucide.ChevronsUpDown]],
                        Ui.DropdownMenuContent.Align(Ui.Align.Start)[
                            Available.Select(queue => Ui.DropdownMenuItem
                                .Key(queue.Slug)
                                .Href(Routes.QueuePage(queue.Slug))[queue.Icon, queue.Title])
                        ]
                    ]
                ]
            ]
        ];
    }

    // Matched against the generated URL rather than by parsing the path, so an unknown slug simply selects
    // nothing instead of half-matching.
    //
    // OrdinalIgnoreCase to agree with QueuePage, which resolves its panel case-insensitively (QueuePage
    // .Load). Comparing Ordinal here meant /_rask/queues/Jobs rendered the Jobs queue perfectly while
    // the crumb and the switcher above it silently vanished — the page working and its chrome disagreeing
    // about whether you were on it.
    private IQueuePanel? CurrentQueue()
    {
        var path = route.Path.TrimEnd('/');
        return Available.FirstOrDefault(q =>
            string.Equals(path, Routes.QueuePage(q.Slug).Path.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
    }

    // Exact for the overview, prefix for the rest — otherwise "/_rask" would light up on every page,
    // since every dashboard path starts with it.
    private bool IsActive(string href, bool exact)
    {
        var path = route.Path.TrimEnd('/');
        var target = href.TrimEnd('/');
        return exact ? string.Equals(path, target, StringComparison.Ordinal) : path.StartsWith(target, StringComparison.Ordinal);
    }

    // The fail-closed default is permissive in Development so `rask dev` just works. That convenience is
    // exactly the thing that gets shipped by accident, so it says so on every page while it applies — and
    // only while it applies: an app that defined the policy has real access control and gets no banner.
    private Component? UnsecuredWarning() =>
        security.IsUnsecured
            ? Ui.Alert.Class("border-amber-200 bg-amber-50 text-amber-900 dark:border-amber-900 dark:bg-amber-950 dark:text-amber-50")[
                Lucide.ShieldAlert,
                Ui.AlertTitle["Unsecured — anyone who can reach this URL can read job payloads, stored emails and logs."],
                Ui.AlertDescription.Class("text-current")[
                    "Define the ",
                    Code.Class("font-mono")[RaskDashboardPolicies.Access],
                    " authorization policy; without one the dashboard denies everyone outside Development."
                ]
            ]
            : null;
}
