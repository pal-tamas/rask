using Rask.Core.Routing;
using Rask.Site.Kit;

namespace Rask.Site.Features.Components;

/// <summary>Where the kit's pages stand on the site.</summary>
internal static class KitDocs
{
    internal static RouteUrl Page(string name) => PageMeta.LinkTo(Routes.KitComponentPage(name));

    internal static RouteUrl View(string name) => Routes.KitExamplePage(name);

    /// <summary>The page's Markdown twin, as a path from the site's root.</summary>
    internal static string MarkdownPath(string name) => $"{Routes.KitComponentPage(name)}.md";
}
