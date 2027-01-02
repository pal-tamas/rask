using System.Net;

namespace Rask.Server.Forms;

/// <summary>A field of an answering page that holds what its reader typed, and not what the page would draw.</summary>
internal sealed record Retyped(PageControl Control, IReadOnlyList<string> Posted, string? Text)
{
    /// <summary>The fields of <paramref name="form" /> whose posted value isn't the one drawn. A secret never comes back, and a field nobody sees was not typed.</summary>
    internal static List<Retyped> Of(PageForm form, PostedFields posted, Func<PageControl, bool> which)
    {
        List<Retyped> typed = [];
        posted.Again();
        foreach (var control in form.Controls)
        {
            if (!control.TakesAValue)
            {
                continue;
            }

            var text = control.IsBox || control.Tag is "select" ? null : posted.Next(control.Name!);
            if (!control.IsSecret && control.Type is not "hidden" && which(control))
            {
                typed.Add(new Retyped(control, posted.All(control.Name!), text));
            }
        }

        return typed;
    }

    internal IEnumerable<PageEdit> Edits(string html)
    {
        if (Control.IsBox)
        {
            return Mark(html, Control.At, "checked", Posted.Contains(Control.Value, StringComparer.Ordinal));
        }

        if (Control.Tag is "select")
        {
            return Control.Options.SelectMany(option => Mark(html, option.At, "selected", Posted.Contains(option.Value, StringComparer.Ordinal)));
        }

        if (Text is null || string.Equals(PageControl.Plain(Text), PageControl.Plain(Control.Value), StringComparison.Ordinal))
        {
            return [];
        }

        var encoded = WebUtility.HtmlEncode(Text);
        var end = HtmlTag.End(html, Control.At);
        if (Control.Tag is "textarea")
        {
            // A line's end right behind the tag is none of the text, so there is one before it.
            return html.IndexOf("</textarea", end, StringComparison.Ordinal) is var until and >= 0 ? [new PageEdit(end, until - end, "\n" + encoded)] : [];
        }

        return [.. Without(html, Control.At, end, " value=\""), new PageEdit(Control.At + 1 + Control.Tag.Length, 0, $" value=\"{encoded}\"")];
    }

    private static IEnumerable<PageEdit> Mark(string html, int at, string name, bool on)
    {
        var end = HtmlTag.End(html, at);
        var begins = html.IndexOf(' ', at, end - at);
        var isOn = begins >= 0 && At(html, begins, end, name) >= 0;
        if (isOn == on)
        {
            return [];
        }

        if (!on)
        {
            return [new PageEdit(At(html, begins, end, name), name.Length + 1, "")];
        }

        return [new PageEdit(html[end - 2] is '/' ? end - 2 : end - 1, 0, " " + name)];
    }

    // An attribute with no value, outside every quoted one.
    private static int At(string html, int from, int end, string name)
    {
        var isQuoted = false;
        for (var i = from; i < end; i++)
        {
            if (html[i] is '"')
            {
                isQuoted = !isQuoted;
            }
            else if (!isQuoted && html[i] is ' ' && string.CompareOrdinal(html, i + 1, name, 0, name.Length) == 0 && html[i + 1 + name.Length] is ' ' or '>' or '/')
            {
                return i;
            }
        }

        return -1;
    }

    // Rask writes every quote inside a value as an entity, so the next one ends it.
    private static IEnumerable<PageEdit> Without(string html, int at, int end, string attribute)
    {
        var begins = html.IndexOf(attribute, at, end - at, StringComparison.Ordinal);
        return begins < 0 ? [] : [new PageEdit(begins, html.IndexOf('"', begins + attribute.Length) + 1 - begins, "")];
    }
}
