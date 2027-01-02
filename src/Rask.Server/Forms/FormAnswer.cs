using System.Net;
using System.Text;

namespace Rask.Server.Forms;

/// <summary>What the page that answers a post says beside itself: sentences at its top, and what was typed, back in its fields.</summary>
/// <param name="Said">The sentences, in the reader's language.</param>
/// <param name="Form">The form it answers, as the page draws it now; null when it has no such form.</param>
/// <param name="Typed">The fields to fill again, by their place among the form's controls.</param>
/// <param name="Rows">The rows the page shows, for that form's next stamp; null when they are too many.</param>
internal sealed record FormAnswer(IReadOnlyList<PageSentence> Said, PageForm? Form, IReadOnlyList<Retyped> Typed, IReadOnlyDictionary<ulong, int>? Rows)
{
    // No ring of the browser's over the border: it has the focus as the place to start from, and is nothing to press.
    private const string Style = "margin:0 0 1rem;padding:.75rem 1rem;border:1px solid currentColor;border-radius:.5rem;outline:none";

    // The kit's own red, which has one for dark pages. Without the kit, one that can be read on white and on black alike (4.5 to 1 on both).
    private const string Red = ";color:var(--destructive,#e12d2d)";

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
        var said = new StringBuilder();
        foreach (var isError in (bool[])[true, false])
        {
            Write(said, [.. Said.Where(one => one.IsError == isError)], isError);
        }

        yield return new PageEdit(Math.Max(at, 0), 0, said.ToString());
    }

    private static void Write(StringBuilder page, List<PageSentence> said, bool isError)
    {
        if (said.Count == 0)
        {
            return;
        }

        // The first box has the focus: who moves by keyboard starts there.
        var focus = page.Length == 0 ? " autofocus" : "";
        page.Append("<div role=\"").Append(isError ? "alert" : "status").Append("\" tabindex=\"-1\"").Append(focus)
            .Append(" data-rask-managed style=\"").Append(Style).Append(isError ? Red : "").Append("\">");
        foreach (var sentence in said)
        {
            page.Append("<p>").Append(WebUtility.HtmlEncode(sentence.Text)).Append("</p>");
        }

        page.Append("</div>");
    }
}
