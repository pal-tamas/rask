using Rask.Core.Routing;
using Rask.Site.Kit;

namespace Rask.Site.Features.Components;

/// <summary>Where the kit's pages stand on the site, and what each says to a search engine.</summary>
internal static class KitDocs
{
    // What a search result says after shadcn's own sentence, the longest that fits.
    private static readonly string[] Endings =
    [
        " shadcn/ui's {0} as a C# component for ASP.NET Core and WebAssembly, with live examples and every step.",
        " shadcn/ui's {0} in C# for ASP.NET Core and WebAssembly, with live examples.",
        " In C#, with live examples of each use and every step it takes.",
        " In C#, with live examples.",
        "",
    ];

    internal static RouteUrl Page(string name) => PageMeta.LinkTo(Routes.KitComponentPage(name));

    internal static RouteUrl View(string name) => Routes.KitExamplePage(name);

    internal static string SearchTitle(KitPageEntry page) => $"{page.Title} component in C#, from shadcn/ui";

    internal static string SearchDescription(KitPageEntry page) =>
        page.Description + Endings.Select(ending => string.Format(System.Globalization.CultureInfo.InvariantCulture, ending, page.Title)).First(ending => page.Description.Length + ending.Length <= 160);

    /// <summary>The page's Markdown twin, as a path from the site's root.</summary>
    internal static string MarkdownPath(string name) => $"{Routes.KitComponentPage(name)}.md";
}
