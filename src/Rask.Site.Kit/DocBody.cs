using System.Text.RegularExpressions;

namespace Rask.Site.Kit;

/// <summary>The Markdown of a guide, drawn: its text as the site writes it (made into HTML by the page that holds the Markdown), and each fenced block of code in a <see cref="CodePane" />, coloured and open, with a button that copies it.</summary>
public sealed partial class DocBody : Component
{
    /// <summary>The Markdown.</summary>
    public required string Markdown { get; set; }

    /// <summary>What turns a run of Markdown without fenced code into HTML: the links and pictures of a guide are resolved by the page that owns them.</summary>
    public required Func<string, string> Prose { get; set; }

    /// <inheritdoc />
    protected override Component? Render() => Div.Class("flex min-w-0 flex-col")[Pieces().OfType<Component>().ToArray()];

    // The page's title stands over it, so a guide's own "# Title" line is not said twice.
    private string Source => TitleLine().Replace(Markdown, "", 1);

    private IEnumerable<Component?> Pieces()
    {
        var from = 0;
        foreach (Match fence in Fence().Matches(Source))
        {
            yield return Text(Source[from..fence.Index], from);
            var language = fence.Groups["language"].Value;
            yield return Div.Key("code-" + fence.Index).Class("my-5")[CodePane.Source(fence.Groups["code"].Value).Language(language.Length == 0 ? "text" : language)];
            from = fence.Index + fence.Length;
        }

        yield return Text(Source[from..], from);
    }

    private Component? Text(string markdown, int at) =>
        string.IsNullOrWhiteSpace(markdown) ? null : Div.Key("text-" + at)[Raw.Value(Prose(markdown))];

    [GeneratedRegex("\\A\\s*# [^\\n]*\\n", RegexOptions.None, 1000)]
    private static partial Regex TitleLine();

    // A fence that begins a line and ends on a line of its own; one inside a list stays in the text, where the page's own highlighter colours it.
    [GeneratedRegex("^```(?<language>[\\w#+.-]*)[^\\n]*\\n(?<code>.*?)\\n```[ \\t]*$", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.ExplicitCapture, 2000)]
    private static partial Regex Fence();
}
