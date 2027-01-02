namespace Rask.Wasm;

/// <summary>
///     The script in the head of a published page that notes what the page's own scripts write on its elements before the runtime is there: an open menu's
///     <c>data-open</c>, an <c>aria-expanded</c>.
/// </summary>
/// <remarks>
///     The app's first frame takes away an attribute it does not have itself, except one the page added (<c>rask-written.ts</c>). That watch came with Rask's
///     scripts, after the page: a menu opened before them closed as the app took over. This is the same watch, begun before the body, in the place where
///     <c>rask-written.ts</c> looks for one that is there already.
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
}
