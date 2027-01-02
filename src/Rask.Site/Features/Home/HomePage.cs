using Rask.Core.Live;
using Rask.Core.Routing;
using Rask.Site.Frame;
using Rask.Site.Kit;

namespace Rask.Site.Pages;

/// <summary>The home page: what it shows is src/Rask.Site.Frame/Home, drawn with the kit of today.</summary>
[Route("/")]
public sealed partial class HomePage : Component
{
    protected override Component? HeadAssets =>
    [
        PageMeta.For(SiteIdentity.Title, SiteIdentity.Description, Routes.HomePage()),
        // With the version of the build: the host lets a browser keep a file for ten minutes, and a page must not meet the script of the one before.
        Script.Src($"{LiveOptions.PathBase}/home.js?v={Uri.EscapeDataString(SiteIdentity.Version)}").Defer(true)
    ];

    protected override Component? Render() => Div.Data("kit", "")[FrontView.Address(SiteRoutes.Of)];
}
