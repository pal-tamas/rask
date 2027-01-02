namespace Rask.Server.Forms;

/// <summary>Finds an opening tag's parts in markup Rask wrote.</summary>
internal static class HtmlTag
{
    /// <summary>Whether a <paramref name="tag" /> begins at <paramref name="at" />.</summary>
    internal static bool Is(string html, int at, string tag) =>
        at >= 0 && at + tag.Length + 1 < html.Length && html[at] == '<' && string.CompareOrdinal(html, at + 1, tag, 0, tag.Length) == 0 && html[at + tag.Length + 1] is ' ' or '>' or '/';

    /// <summary>The index behind the <c>&gt;</c> that ends the tag beginning at <paramref name="at" />; -1 when none does.</summary>
    internal static int End(string html, int at)
    {
        var isQuoted = false;
        for (var i = at; i < html.Length; i++)
        {
            if (html[i] == '"')
            {
                isQuoted = !isQuoted;
            }
            else if (html[i] == '>' && !isQuoted)
            {
                return i + 1;
            }
        }

        return -1;
    }
}
