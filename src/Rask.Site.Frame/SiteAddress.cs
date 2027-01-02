using Rask.Core.Live;
using Rask.Core.Routing;

namespace Rask.Site;

/// <summary>The site's addresses, where no route can be named: each is written here once, and a test holds it to the route.</summary>
public static class SiteAddress
{
    /// <summary>The home page.</summary>
    public const string Home = "/";

    /// <summary>The documentation.</summary>
    public const string Docs = "/docs";

    /// <summary>The kit's components.</summary>
    public const string Components = "/docs/components";

    /// <summary>The kit's charts.</summary>
    public const string Charts = Components + "/area-charts";

    /// <summary>What the search reads: every page's title, group and address, written when the site is published.</summary>
    public const string SearchIndex = "/search.json";

    /// <summary>The id of the left menu's element, which the bar's menu button names.</summary>
    public const string MenuElement = "site-menu";

    /// <summary>The id of the bar's links on a phone, for a page without the left menu.</summary>
    public const string TabsElement = "site-tabs";

    /// <summary>A component's page of the kit.</summary>
    public static string Component(string name) => Components + "/" + name;

    /// <summary>shadcn's blocks.</summary>
    public const string Blocks = "/blocks";

    /// <summary>A guide.</summary>
    public static string Guide(string slug) => Docs + "/" + slug;

    /// <summary>As a link carries it: under the site's base, with the slash the host answers at. The browser loads it.</summary>
    public static RouteUrl Link(string path) => LiveOptions.PathBase + PageMeta.CanonicalPath(path);
}
