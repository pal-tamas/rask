using Rask.Core.Routing;
using Rask.Site.Frame;

namespace Rask.Site;

/// <summary>The documentation's frame: the site's bar, the left menu, the page, the foot. Every page under <c>/docs</c> stands in it.</summary>
[Route("/docs")]
public sealed partial class DocsLayout(RouteState route) : Component
{
    private static readonly IReadOnlyList<SiteMenuGroup> Menu = SiteMenus.Groups();

    /// <inheritdoc />
    protected override async Task OnMount() => route.Changed += OnRouteChanged;

    /// <inheritdoc />
    protected override async Task OnUnmount() => route.Changed -= OnRouteChanged;

    private void OnRouteChanged(object? sender, EventArgs e) => StateHasChanged();

    /// <inheritdoc />
    protected override Component? Render()
    {
        var path = route.Path.Length > 1 ? route.Path.TrimEnd('/') : route.Path;
        return Div.Data("kit", "")[
            Div.Class("flex min-h-svh flex-col bg-background text-foreground")[
                SiteBar.Address(SiteRoutes.Of).Menu(true).Current(SiteMenus.Section(path)),
                Div.Class("mx-auto flex w-full max-w-[1440px] flex-1 px-4 md:px-6")[
                    SiteMenu.Groups(Menu).Address(SiteRoutes.Of).Current(path),
                    Main.Id("main").Class("flex min-w-0 flex-1")[Outlet]],
                SiteFoot.Address(SiteRoutes.Of)]];
    }
}
