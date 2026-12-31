using Rask.Core.Live;
using Rask.Core.Routing;

namespace Rask.Site;

/// <summary>The addresses the site's two apps share: neither has a route of the other, so each is written here once and a test holds it to the route.</summary>
public static class SiteAddress
{
    /// <summary>The home page, an app of its own.</summary>
    public const string Home = "/";

    /// <summary>The documentation.</summary>
    public const string Docs = "/docs";

    /// <summary>The kit's components.</summary>
    public const string Components = "/ui/components";

    /// <summary>A guide.</summary>
    public static string Guide(string slug) => Docs + "/guides/" + slug;

    /// <summary>As a link carries it: under the site's base, with the slash the host answers at. The browser loads it, for it may be the other app's.</summary>
    public static RouteUrl Link(string path) => LiveOptions.PathBase + PageMeta.CanonicalPath(path);
}
