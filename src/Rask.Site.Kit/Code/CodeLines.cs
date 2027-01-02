using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Rask.Site.Kit;

/// <summary>Coloured code as HTML, a block for each line: one that is too long goes on in the next, further in than it began, so none is cut or scrolled to.</summary>
internal static partial class CodeLines
{
    private static readonly ConcurrentDictionary<(string, string), string> Drawn = new();

    internal static string Of(string source, string language) => Drawn.GetOrAdd((source, language), static key => Lines(Coloured.Spans(key.Item1, key.Item2)));

    // A comment over several lines is one span of the highlighter's: it is closed at a line's end and opened again in the next.
    private static string Lines(string html)
    {
        var all = new StringBuilder(html.Length * 2);
        var open = new Stack<string>();
        foreach (var line in html.ReplaceLineEndings("\n").Split('\n'))
        {
            var inside = string.Concat(open.Reverse());
            foreach (var tag in Tag().Matches(line).Select(static m => m.Value))
            {
                if (tag[1] == '/')
                {
                    open.Pop();
                }
                else
                {
                    open.Push(tag);
                }
            }

            // The spaces a line starts with are there to be copied and take no room: the line is moved in by as many, so what follows them never wraps away from them.
            var code = line.TrimStart(' ');
            var indent = line.Length - code.Length;
            all.Append(CultureInfo.InvariantCulture, $"<span class=\"l\" style=\"--i:{indent + 2}\">")
                .Append(indent == 0 ? "" : $"<span class=\"w\">{new string(' ', indent)}</span>").Append(inside).Append(Breakable(code)).Append(string.Concat(open.Select(static _ => "</span>"))).Append("\n</span>");
        }

        return all.ToString();
    }

    // Where a line too long for a phone may go on in the next: after an opening bracket or a comma, and before a member. A name is cut only where
    // nothing else fits (overflow-wrap). <wbr> is no text, so what is copied is the code as it was written.
    private static string Breakable(string line) => string.Concat(Tag().Split(line).Zip([.. Tag().Matches(line).Select(static m => m.Value), ""], (text, tag) => Break().Replace(text, "<wbr>") + tag));

    [GeneratedRegex(@"(?<=[(\[,])|(?<=[\w)\]>])(?=\.[A-Za-z])|(?<!^)(?=\.[A-Z])", RegexOptions.None, 1000)]
    private static partial Regex Break();

    [GeneratedRegex("</?span[^>]*>", RegexOptions.None, 1000)]
    private static partial Regex Tag();
}
