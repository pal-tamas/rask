namespace Rask.Core.Live;

/// <summary>
///     The script in the head of a page that notes what the page's own scripts write on its elements before the runtime is there: a theme's
///     attribute on <c>html</c>, an open menu's <c>data-open</c>, an <c>aria-expanded</c>.
/// </summary>
/// <remarks>
///     A page drawn anew takes away an attribute the render does not have, except one the page added (<c>rask-written.ts</c>). That watch comes with Rask's
///     scripts, after the page: a menu opened before them closed as a browser app took over, and a theme written by a script in the head was lost when a
///     deploy took the session of a server's page. This is the same watch, begun before the first script, in the place where <c>rask-written.ts</c> looks
///     for one that is there already.
/// </remarks>
internal static class EarlyMarks
{
    private const string HeadClose = "</head>";

    private const string Tag =
        "<script data-rask-managed>(function(){var w=window,a=new WeakMap;if(w.__raskWritten)return;" +
        "var o=new MutationObserver(function(r){r.forEach(function(m){var n=m.attributeName,e=m.target,s;" +
        "if(m.oldValue!==null||!e.hasAttribute(n))return;s=a.get(e);if(!s)a.set(e,s=new Set);s.add(n);});});" +
        "o.observe(document,{attributes:true,attributeOldValue:true,subtree:true});w.__raskWritten={added:a,watch:o,depth:0};})();</script>";

    /// <summary><paramref name="html" /> with the script before the first one in its head, whose marks count too (a theme's on <c>html</c>); as it was when it has no head.</summary>
    internal static string AddTo(string html)
    {
        var end = html.IndexOf(HeadClose, StringComparison.OrdinalIgnoreCase);
        if (end < 0)
        {
            return html;
        }

        var script = html.AsSpan(0, end).IndexOf("<script", StringComparison.OrdinalIgnoreCase);
        var at = script < 0 ? end : script;
        return string.Concat(html.AsSpan(0, at), Tag, html.AsSpan(at));
    }

    /// <summary>
    ///     As <see cref="AddTo" />, but only for a page with a script of the app's own in its head. On a server's page Rask's scripts run before the kit's, so
    ///     nothing else writes before them: every other page is spared the bytes, and an inline script its content security policy may refuse.
    /// </summary>
    internal static string AddWhereAnAppWrites(string html)
    {
        var end = html.IndexOf(HeadClose, StringComparison.OrdinalIgnoreCase);
        for (var at = 0; end > 0 && (at = html.IndexOf("<script", at, end - at, StringComparison.OrdinalIgnoreCase)) >= 0; at++)
        {
            var close = html.IndexOf('>', at);
            if (close > 0 && RunsForTheApp(html.AsSpan(at, close - at)))
            {
                return AddTo(html);
            }
        }

        return html;
    }

    // Rask marks what it writes itself, and serves its scripts below /rask/ and /_rask/. JSON is no script.
    private static bool RunsForTheApp(ReadOnlySpan<char> tag) =>
        !tag.Contains("data-rask-managed", StringComparison.Ordinal)
        && !tag.Contains("data-rask-appearance", StringComparison.Ordinal)
        && !tag.Contains("/rask/rask", StringComparison.Ordinal)
        && !tag.Contains("/_rask/", StringComparison.Ordinal)
        && !tag.Contains("json\"", StringComparison.OrdinalIgnoreCase);
}
