using System.Text;

namespace Rask.Server.Forms;

/// <summary>A change of a page's markup: <paramref name="Length" /> characters at <paramref name="At" /> become <paramref name="Text" />.</summary>
internal readonly record struct PageEdit(int At, int Length, string Text)
{
    /// <summary><paramref name="html" /> with every one of <paramref name="edits" />, each of which speaks of the markup as it was.</summary>
    internal static string All(string html, IEnumerable<PageEdit> edits)
    {
        var written = new StringBuilder(html.Length + 1024);
        var at = 0;
        foreach (var edit in edits.OrderBy(static edit => edit.At))
        {
            written.Append(html, at, edit.At - at).Append(edit.Text);
            at = edit.At + edit.Length;
        }

        return at == 0 ? html : written.Append(html, at, html.Length - at).ToString();
    }
}
