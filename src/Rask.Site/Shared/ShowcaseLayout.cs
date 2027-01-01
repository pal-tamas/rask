using Rask.Core.Components;
using Rask.Core.Live;
using Rask.Core.Routing;

namespace Rask.Site;

// Rooted at /docs, not /, and that is what makes one app out of what used to be two.
//
// The landing page and the showcase were separate WASM apps, published to / and /docs/ and stitched
// together by the Pages workflow. Merged into one app they both wanted /, which is a real collision
// (RASK031) rather than a technicality: a page at a layout's own prefix leaves which one renders
// arbitrary. Rooting the layout where the showcase was already published resolves it and costs
// nothing — every rask.sh/docs/... URL, every guide link and every reference in the docs still
// resolves to the same page it did before the merge.
[Route("/docs")]
public sealed partial class ShowcaseLayout(RouteState route) : Component
{
    // Drawn at every render of the page, for the address it is at: cheap, for the menu is drawn again only for another address. No lifecycle code: a page under this
    // layout with nothing live in it never starts the app.
    protected override bool BypassRenderCache => true;

    protected override Component? Render() =>
    [
        // THE LANDING PAGE'S BAR, not one shaped like it: a visitor crossing from `/` to `/docs` keeps the
        // same header. The hamburger is the only thing the docs add, and it has to be in the bar because that
        // is where a thumb reaches for it. It is the kit's sidebar toggle — a label for the sidebar's checkbox,
        // so the sidebar opens on a prerendered page with no runtime — and it hides itself where the sidebar docks.
        SiteHeader
            .FullBleed(true)
            .Current(SiteAddress.Docs)
            .Leading(Ui.SidebarToggle
                .Icon(Ui.IconName.Bars3)
                .Class("hamburger-btn size-11")),
        // Flux's sidebar layout, under the site's own bar: whatever holds Ui.Main is the grid, so the two are
        // wrapped — the bar is above the grid, not a row of it. Docked from md up and sliding over the page
        // below it; the open state is the sidebar's checkbox, which the runtime unchecks when a navigation completes.
        // The docked sidebar sits under the sticky bar rather than under the viewport's top edge, and clears
        // the bar and the notch while it slides over the page. `!` where the kit sets the same property.
        Div.Class("app-shell")[
            Ui.Sidebar
                .Sticky(true)
                .Collapsible(Ui.SidebarCollapsible.Mobile)
                .Breakpoint(Ui.Breakpoint.Md)
                .Class("side-nav w-72! gap-2! overflow-hidden! border-e border-zinc-200 dark:border-white/10 bg-white dark:bg-zinc-800 px-3! "
                       + "pt-[calc(var(--nav-h)+env(safe-area-inset-top))]! md:top-(--nav-h)! "
                       + "md:h-[calc(100dvh-var(--nav-h))] md:max-h-[calc(100dvh-var(--nav-h))]! md:w-[280px]! md:pt-4!")[
                DocsNav.Path(route.Path)
            ],
            // The landmark: where a screen reader jumps to, and where focus goes after a navigation.
            Ui.Main.Class("min-w-0 px-3! py-4! pb-[calc(2rem_+_env(safe-area-inset-bottom))]! md:px-5!")[
                Div.Class("page-main mx-auto max-w-[1280px] page-main-inner")[Outlet]
            ]
        ],
        // Once, for every page under this layout: where a form's ConfirmLeave and an action's .Confirm("…") ask, in
        // place of the browser's `confirm` and `prompt`.
        Ui.ConfirmLeave,
        Ui.Confirm
    ];
}
