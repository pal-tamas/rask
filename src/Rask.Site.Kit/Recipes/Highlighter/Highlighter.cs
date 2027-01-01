namespace Rask.Site.Kit;

/// <summary>Colours code and terminal output for a <c>CodeBlockLine</c>, in GitHub's light and dark colours.</summary>
internal static class Highlighter
{
    /// <summary>One component per line of <paramref name="code" />. A language that is not in the list, and none at all, gives plain lines.</summary>
    public static IReadOnlyList<Component> HighlightCode(string code, string language)
    {
        var text = code.EndsWith('\n') ? code[..^1] : code; // it would be an empty line more
        IEnumerable<(string Text, string? Colour)> pieces = language.ToLowerInvariant() switch
        {
            "ansi" => Terminal(text),
            _ => Coloured.Pieces(text, language).Select(static piece => (piece.Text, piece.Kind is { } kind ? Colour(kind) : null)).ToList(),
        };

        return [.. Lines(pieces)];
    }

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

    // What each stretch of the code is was found when the docs were generated (Coloured).
    private static string? Colour(char kind) => kind switch
    {
        'k' => "text-[#cf222e] dark:text-[#ff7b72]",
        's' => "text-[#0a3069] dark:text-[#a5d6ff]",
        'c' => "text-[#59636e] dark:text-[#9198a1]",
        'n' or 'e' or 'a' => "text-[#0550ae] dark:text-[#79c0ff]",
        't' => "text-[#953800] dark:text-[#ffa657]",
        'g' => "text-[#116329] dark:text-[#7ee787]",
        _ => null,
    };
}
