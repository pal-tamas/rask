using Rask.Core.Live;

namespace Rask.Site;

/// <summary>The search of the docs' menu and of the components': the browser's alone (wwwroot/menus.js), so a page needs no app started for its menu.</summary>
internal static class MenuSearch
{
    /// <summary>Its script's address, with the version of the build: a page must not meet the script of the one before.</summary>
    internal static string Script => $"{LiveOptions.PathBase}/menus.js?v={Uri.EscapeDataString(SiteIdentity.Version)}";
}
