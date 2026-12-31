namespace Rask.Site.Frame;

/// <summary>The bolt and the name, which lead home.</summary>
public sealed partial class SiteBrand : Component
{
    /// <summary>The link to one of the site's addresses, as <see cref="SiteTabs.Address" /> takes it.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        NavLink.Href(Address(SiteAddress.Home)).Class("app-brand flex items-center gap-1.5 rounded-md text-[1.0625rem] font-semibold tracking-[-0.02em] text-foreground no-underline outline-none focus-visible:ring-3 focus-visible:ring-ring/50")[
            Svg.ViewBox("22 6 80 108").Width("13").Height("18").Class("text-[oklch(0.53_0.21_285)] dark:text-[oklch(0.75_0.15_290)]").Aria("hidden", "true")[
                SvgPath.D("M72 14 L30 64 L54 64 L48 106 L94 54 L68 54 Z").Fill("currentColor")],
            "Rask"];
}
