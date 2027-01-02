namespace Rask.Server.Forms;

/// <summary>A change of a page's markup: <paramref name="Length" /> characters at <paramref name="At" /> become <paramref name="Text" />.</summary>
internal readonly record struct PageEdit(int At, int Length, string Text)
{
    /// <summary><paramref name="html" /> with every one of <paramref name="edits" />, each of which speaks of the markup as it was. One copy, whatever their number.</summary>
    internal static string All(string html, List<PageEdit> edits)
    {
        if (edits.Count == 0)
        {
            return html;
        }

        // In the order of the page; two at one place in the order they were said.
        PageEdit[] sorted = [.. edits.OrderBy(static edit => edit.At)];
        var length = html.Length;
        foreach (var edit in sorted)
        {
            length += edit.Text.Length - edit.Length;
        }

        return string.Create(length, (html, sorted), static (written, all) =>
        {
            var at = 0;
            foreach (var edit in all.sorted)
            {
                all.html.AsSpan(at, edit.At - at).CopyTo(written);
                written = written[(edit.At - at)..];
                edit.Text.CopyTo(written);
                written = written[edit.Text.Length..];
                at = edit.At + edit.Length;
            }

            all.html.AsSpan(at).CopyTo(written);
        });
    }
}
