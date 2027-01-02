using System.Net;
using System.Text;

namespace Rask.Server.Forms;

/// <summary>What the page that answers a post says beside itself: sentences at its top, and what was typed, back in its fields.</summary>
/// <param name="Said">The sentences, in the reader's language.</param>
/// <param name="Form">The form it answers, as the page draws it now; null when it has no such form.</param>
/// <param name="Typed">The fields to fill again, by their place among the form's controls.</param>
/// <param name="Rows">The rows the page shows, for that form's next stamp; null when they are too many.</param>
internal sealed record FormAnswer(IReadOnlyList<string> Said, PageForm? Form, IReadOnlyList<Retyped> Typed, IReadOnlyDictionary<ulong, int>? Rows)
{
    private const string Style = "margin:0 0 1rem;padding:.75rem 1rem;border:1px solid currentColor;border-radius:.5rem";

    /// <summary>What has to be written into <paramref name="html" /> for it.</summary>
    internal IEnumerable<PageEdit> Edits(string html)
    {
        foreach (var field in Typed)
        {
            foreach (var edit in field.Edits(html))
            {
                yield return edit;
            }
        }

        if (Said.Count == 0)
        {
            yield break;
        }

        // Before the page's own content, and first for who moves by keyboard or listens.
        var main = html.IndexOf("<main", StringComparison.Ordinal);
        var at = HtmlTag.End(html, HtmlTag.Is(html, main, "main") ? main : Math.Max(0, html.IndexOf("<body", StringComparison.Ordinal)));
        var said = new StringBuilder("<div role=\"alert\" tabindex=\"-1\" autofocus data-rask-managed style=\"" + Style + "\">");
        foreach (var sentence in Said)
        {
            said.Append("<p>").Append(WebUtility.HtmlEncode(sentence)).Append("</p>");
        }

        yield return new PageEdit(Math.Max(at, 0), 0, said.Append("</div>").ToString());
    }
}
