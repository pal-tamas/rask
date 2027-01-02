using ColorCode;
using ColorCode.Common;
using ColorCode.Parsing;

namespace Rask.Site.Kit;

/// <summary>Colours code and terminal output for a <c>CodeBlockLine</c>, in GitHub's light and dark colours.</summary>
internal static class Highlighter
{
    /// <summary>One component per line of <paramref name="code" />. A language that is not in the list, and none at all, gives plain lines.</summary>
    public static IReadOnlyList<Component> HighlightCode(string code, string language)
    {
        var text = code.EndsWith('\n') ? code[..^1] : code; // it would be an empty line more
        var pieces = language.ToLowerInvariant() switch
        {
            "ansi" => Terminal(text),
            var name when Language(name) is { } known => new Painter().Paint(text, known),
            _ => [(text, null)],
        };

        return [.. Lines(pieces)];
    }

    // Add the languages you need: ColorCode has more, and takes one of your own.
    private static ILanguage? Language(string name) => name switch
    {
        "css" => Languages.Css,
        "csharp" or "cs" => Languages.CSharp,
        "html" or "xml" => Languages.Html,
        "javascript" or "js" or "jsx" or "json" => Languages.JavaScript,
        "markdown" or "md" => Languages.Markdown,
        "python" or "py" => Languages.Python,
        "sql" => Languages.Sql,
        "typescript" or "ts" or "tsx" => Languages.Typescript,
        _ => null,
    };

    private static IEnumerable<Component> Lines(IEnumerable<(string Text, string? Colour)> pieces)
    {
        var line = new List<Component?>();
        foreach (var (text, colour) in pieces)
        {
            var rows = text.Split('\n');
            for (var at = 0; at < rows.Length; at++)
            {
                if (at > 0)
                {
                    yield return Line(line);
                    line = [];
                }

                if (rows[at].Length > 0)
                {
                    line.Add(colour is null ? rows[at] : Markup.Span.Class(colour)[rows[at]]);
                }
            }
        }

        yield return Line(line);
    }

    private static Component Line(List<Component?> pieces) => pieces.Count == 0 ? "" : (Component)([.. pieces]);

    // The marks a program colours a terminal with, `\e[32m`. A colour ends with its line.
    private static IEnumerable<(string Text, string? Colour)> Terminal(string output)
    {
        foreach (var (line, at) in output.Split('\n').Select(static (line, at) => (line, at)))
        {
            var pieces = line.Split('\e');
            yield return ((at == 0 ? "" : "\n") + pieces[0], null);
            foreach (var piece in pieces.Skip(1))
            {
                var end = piece.IndexOf('m', StringComparison.Ordinal);
                yield return (piece[(end + 1)..], end < 1 ? null : TerminalColour(piece[1..end]));
            }
        }
    }

    private static string? TerminalColour(string mark) => mark switch
    {
        "1" => "font-semibold",
        "2" => "opacity-60",
        "31" or "91" => "text-[#cf222e] dark:text-[#ff7b72]",
        "32" or "92" => "text-[#116329] dark:text-[#3fb950]",
        "33" or "93" => "text-[#4d2d00] dark:text-[#d29922]",
        "34" or "94" => "text-[#0969da] dark:text-[#58a6ff]",
        "35" or "95" => "text-[#8250df] dark:text-[#bc8cff]",
        "36" or "96" => "text-[#1b7c83] dark:text-[#39c5cf]",
        "90" => "text-[#59636e] dark:text-[#9198a1]",
        _ => null,
    };

    // ColorCode finds what each stretch of the code is.
    private sealed class Painter() : CodeColorizerBase(null, null)
    {
        private readonly List<(string Text, string? Colour)> _pieces = [];

        public List<(string Text, string? Colour)> Paint(string code, ILanguage language)
        {
            languageParser.Parse(code, language, Write);
            return _pieces;
        }

        protected override void Write(string parsedSourceCode, IList<Scope> scopes)
        {
            var colours = new string?[parsedSourceCode.Length];
            foreach (var scope in scopes)
            {
                Mark(scope);
            }

            for (int from = 0, at = 1; at <= colours.Length; at++)
            {
                if (at == colours.Length || colours[at] != colours[from])
                {
                    _pieces.Add((parsedSourceCode[from..at], colours[from]));
                    from = at;
                }
            }

            // What stands in a scope says more of its own stretch than the scope around it.
            void Mark(Scope scope)
            {
                if (Colour(scope.Name) is { } colour)
                {
                    Array.Fill(colours, colour, scope.Index, Math.Min(scope.Length, colours.Length - scope.Index));
                }

                foreach (var inner in scope.Children)
                {
                    Mark(inner);
                }
            }
        }

        private static string? Colour(string kind) => kind switch
        {
            ScopeName.Keyword or ScopeName.ControlKeyword or ScopeName.PseudoKeyword or ScopeName.PreprocessorKeyword => "text-[#cf222e] dark:text-[#ff7b72]",
            ScopeName.String or ScopeName.StringCSharpVerbatim or ScopeName.CssPropertyValue or ScopeName.HtmlAttributeValue => "text-[#0a3069] dark:text-[#a5d6ff]",
            ScopeName.Comment or ScopeName.HtmlComment or ScopeName.XmlDocComment or ScopeName.XmlDocTag => "text-[#59636e] dark:text-[#9198a1]",
            ScopeName.Number or ScopeName.StringEscape or ScopeName.CssPropertyName or ScopeName.HtmlAttributeName => "text-[#0550ae] dark:text-[#79c0ff]",
            ScopeName.ClassName or ScopeName.Type or ScopeName.TypeVariable => "text-[#953800] dark:text-[#ffa657]",
            ScopeName.CssSelector or ScopeName.HtmlElementName => "text-[#116329] dark:text-[#7ee787]",
            _ => null,
        };
    }
}
