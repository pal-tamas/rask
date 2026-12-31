using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Rask.Site.Kit;

/// <summary>Coloured code as HTML, a block for each line: one that is too long goes on in the next, further in than it began, so none is cut or scrolled to.</summary>
internal static partial class CodeLines
{
    // GitHub's two themes, as Tailwind classes: this file is where the site's stylesheet finds them.
    private static readonly Dictionary<string, string> Colours = new(StringComparer.Ordinal)
    {
        ["keyword"] = "text-[#cf222e] dark:text-[#ff7b72]",
        ["preprocessorKeyword"] = "text-[#cf222e] dark:text-[#ff7b72]",
        ["string"] = "text-[#0a3069] dark:text-[#a5d6ff]",
        ["stringCSharpVerbatim"] = "text-[#0a3069] dark:text-[#a5d6ff]",
        ["stringEscape"] = "text-[#0550ae] dark:text-[#79c0ff]",
        ["comment"] = "text-[#59636e] dark:text-[#9198a1]",
        ["xmlDocComment"] = "text-[#59636e] dark:text-[#9198a1]",
        ["xmlDocTag"] = "text-[#59636e] dark:text-[#9198a1]",
        ["number"] = "text-[#0550ae] dark:text-[#79c0ff]",
        ["className"] = "text-[#953800] dark:text-[#ffa657]",
        ["cssSelector"] = "text-[#116329] dark:text-[#7ee787]",
        ["cssPropertyName"] = "text-[#0550ae] dark:text-[#79c0ff]",
        ["cssPropertyValue"] = "text-[#0a3069] dark:text-[#a5d6ff]",
        ["htmlElementName"] = "text-[#116329] dark:text-[#7ee787]",
        ["htmlAttributeName"] = "text-[#0550ae] dark:text-[#79c0ff]",
        ["htmlAttributeValue"] = "text-[#0a3069] dark:text-[#a5d6ff]",
    };

    private static readonly ConcurrentDictionary<(string, string), string> Drawn = new();

    internal static string Of(string source, string language) => Drawn.GetOrAdd((source, language), static key =>
    {
        var text = key.Item1.Trim('\r', '\n').TrimEnd();
        var html = SyntaxHighlighter.LanguageFor(key.Item2) is { } known ? SyntaxHighlighter.Highlight(text, known) : WebUtility.HtmlEncode(text);
        return Lines(Token().Replace(html, static m => Colours.TryGetValue(m.Groups["kind"].Value, out var colour) ? $"<span class=\"{colour}\">" : "<span>"));
    });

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
            all.Append(CultureInfo.InvariantCulture, $"<span class=\"relative block pr-10 -indent-[2ch] whitespace-pre-wrap [overflow-wrap:anywhere]\" style=\"padding-left:calc(1rem + {indent + 2}ch)\">")
                .Append(indent == 0 ? "" : $"<span class=\"absolute left-4 indent-0\">{new string(' ', indent)}</span>").Append(inside).Append(Breakable(code)).Append(string.Concat(open.Select(static _ => "</span>"))).Append("\n</span>");
        }

        return all.ToString();
    }

    // Where a line too long for a phone may go on in the next: after an opening bracket or a comma, and before a member. A name is cut only where
    // nothing else fits (overflow-wrap). <wbr> is no text, so what is copied is the code as it was written.
    private static string Breakable(string line) => string.Concat(Tag().Split(line).Zip([.. Tag().Matches(line).Select(static m => m.Value), ""], (text, tag) => Break().Replace(text, "<wbr>") + tag));

    [GeneratedRegex(@"(?<=[(\[,])|(?<=[\w)\]>])(?=\.[A-Za-z])|(?<!^)(?=\.[A-Z])", RegexOptions.None, 1000)]
    private static partial Regex Break();

    [GeneratedRegex("<span class=\"(?<kind>\\w+)\">", RegexOptions.None, 1000)]
    private static partial Regex Token();

    [GeneratedRegex("</?span[^>]*>", RegexOptions.None, 1000)]
    private static partial Regex Tag();
}
