using System.Collections.Frozen;
using System.Net;
using System.Text;

namespace Rask.Site.Kit;

/// <summary>
///     Code with its colours, made when the docs were generated (scripts/docs/colour.cs: Roslyn's classifier for C#) and written into <c>Generated/colours.txt</c>
///     as runs of a kind and a length. Only the result is here: no highlighter runs on the page or goes out with the site. Code that has no entry is shown plain.
/// </summary>
internal static class Coloured
{
    private static readonly Lazy<FrozenDictionary<string, string>> Runs = new(Read);

    /// <summary>The text in pieces, each with the kind of its colour (<c>k</c>, <c>s</c> …) or none.</summary>
    internal static IReadOnlyList<(string Text, char? Kind)> Pieces(string source, string language)
    {
        var text = CodeKey.Text(source);
        if (CodeKey.Language(language) is not { } known || !Runs.Value.TryGetValue(CodeKey.Of(known, text), out var runs))
        {
            return [(text, null)];
        }

        var pieces = new List<(string, char?)>();
        var at = 0;
        for (var i = 0; i < runs.Length;)
        {
            var kind = runs[i++];
            var length = 0;
            while (i < runs.Length && char.IsAsciiDigit(runs[i]))
            {
                length = (length * 10) + (runs[i++] - '0');
            }

            pieces.Add((text.Substring(at, length), kind == '_' ? null : kind));
            at += length;
        }

        if (at < text.Length)
        {
            pieces.Add((text[at..], null));
        }

        return pieces;
    }

    /// <summary>The text as HTML, each coloured stretch in a <c>span</c> of the kind's class (<c>k</c> keyword, <c>s</c> string, <c>c</c> comment …), the rest as it is.</summary>
    internal static string Spans(string source, string language)
    {
        var text = CodeKey.Text(source);
        if (CodeKey.Language(language) is not { } known || !Runs.Value.TryGetValue(CodeKey.Of(known, text), out var runs))
        {
            return WebUtility.HtmlEncode(text);
        }

        var html = new StringBuilder(text.Length * 2);
        var at = 0;
        for (var i = 0; i < runs.Length;)
        {
            var kind = runs[i++];
            var length = 0;
            while (i < runs.Length && char.IsAsciiDigit(runs[i]))
            {
                length = (length * 10) + (runs[i++] - '0');
            }

            var piece = WebUtility.HtmlEncode(text.Substring(at, length));
            if (kind == '_')
            {
                html.Append(piece);
            }
            else
            {
                html.Append("<span class=\"").Append(kind).Append("\">").Append(piece).Append("</span>");
            }

            at += length;
        }

        return html.Append(WebUtility.HtmlEncode(text[at..])).ToString();
    }

    /// <summary>Whether the code has its colours made: the gate that says the generator is to run again.</summary>
    internal static bool Has(string source, string language) =>
        CodeKey.Language(language) is not { } known || Runs.Value.ContainsKey(CodeKey.Of(known, CodeKey.Text(source)));

    private static FrozenDictionary<string, string> Read()
    {
        using var stream = typeof(Coloured).Assembly.GetManifestResourceStream("colours.txt");
        if (stream is null)
        {
            return FrozenDictionary<string, string>.Empty;
        }

        using var reader = new StreamReader(stream);
        var all = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (line.IndexOf(' ', StringComparison.Ordinal) is var space and > 0)
            {
                all[line[..space]] = line[(space + 1)..];
            }
        }

        return all.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
