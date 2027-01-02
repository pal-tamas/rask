using System.Text.RegularExpressions;
using Markdig;

namespace Rask.Site.Kit;

/// <summary>The Markdown of a page, drawn: its text as shadcn's own site sets it, its code in a pane, each example running over its code.</summary>
internal sealed partial class KitDocument : Component
{
    private const string Text =
        "[&_h2]:mt-6 [&_h2]:scroll-mt-28 [&_h2]:text-xl [&_h2]:font-medium [&_h2]:tracking-tight [&_h3]:mt-4 [&_h3]:scroll-mt-28 [&_h3]:text-lg [&_h3]:font-medium [&_h3]:tracking-tight "
        + "[&_p]:leading-relaxed [&_p+p]:mt-4 [&_:is(h2,h3)+p]:mt-3 [&_ul]:my-2 [&_ul]:ml-6 [&_ul]:list-disc [&_li]:mt-2 [&_a]:font-medium [&_a]:underline [&_a]:underline-offset-4 "
        + "[&_code]:rounded-md [&_code]:bg-muted [&_code]:px-[0.3rem] [&_code]:py-[0.2rem] [&_code]:font-mono [&_code]:text-[0.8rem] [&_code]:[overflow-wrap:anywhere] "
        + "[&_table]:my-4 [&_table]:block [&_table]:overflow-x-auto [&_table]:text-sm [&_tr]:border-b [&_th]:px-3 [&_th]:py-2 [&_th]:text-left [&_th]:font-medium [&_td]:px-3 [&_td]:py-2 [&_td]:align-top [&_td:first-child]:whitespace-nowrap [&_td_code]:[overflow-wrap:normal] [&_td:last-child]:w-full [&_td:last-child]:min-w-60";

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UsePipeTables().Build();

    public required string Markdown { get; set; }

    /// <summary>This page's own name, for a link to one of its sections: a bare <c>#id</c> goes to the site's root, which its base is.</summary>
    public required string Name { get; set; }

    /// <summary>The address of a page of the kit by its name, for a link from one to another.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    /// <summary>The address of an example alone, for one that needs a window of its own.</summary>
    public required Func<string, RouteUrl> View { get; set; }

    // The headings still to come. The page is drawn piece by piece, and an id that two of them had would lead to the first.
    private readonly Queue<string> _ids = [];

    protected override Component? Render()
    {
        // Each stretch between two examples is one piece and stands in a box that is no box of its own, so that the page lays out as one column.
        var written = Write();
        var pieces = new List<Component?>();
        for (var i = 0; i < written.Gaps.Count; i++)
        {
            pieces.Add(Div.Key("piece-" + i).Class("contents")[written.Gaps[i]]);
            if (i < written.Examples.Count)
            {
                var live = written.Examples[i];
                pieces.Add(KitExample.Key($"{live.Name}-{live.At}").Name(live.Name).Code(live.Code).Room(live.Room).View(live.IsBlock ? View.Invoke(live.Name).ToString() : null));
            }
        }

        return Div.Class("flex min-w-0 flex-col gap-6 text-[0.9375rem]")[pieces.OfType<Component>().ToArray()];
    }

    /// <summary>The page drawn in its parts, for an app that puts them in its own layout: each stretch of text and code between two examples, and the examples.</summary>
    internal KitWritten Write()
    {
        _ids.Clear();
        foreach (var heading in (KitPages.Find(Name) ?? KitPages.Introduction).Headings)
        {
            _ids.Enqueue(heading.Id);
        }

        var (gaps, examples) = (new List<Component[]>(), new List<KitLive>());
        foreach (var gap in Gaps(Split(Markdown)))
        {
            gaps.Add(gap.Blocks.Select(Draw).OfType<Component>().ToArray());
            if (gap.Next is { } live)
            {
                examples.Add(live);
            }
        }

        return new KitWritten(gaps, examples);
    }

    private Component? Draw(KitSegment segment) => segment switch
    {
        KitProse prose => Prose(prose.Markdown, prose.At),
        KitCode code => CodePane.Key("code-" + code.At).Source(code.Code).Language(code.Language).Title(code.File).IsLow(true),
        _ => null,
    };

    /// <summary>The page in order: what is written, the code that stands by itself, and the examples. Read from the Markdown alone.</summary>
    internal static IReadOnlyList<KitSegment> Split(string page)
    {
        var (segments, from) = (new List<KitSegment>(), 0);
        foreach (Match piece in Piece().Matches(page))
        {
            if (!string.IsNullOrWhiteSpace(page[from..piece.Index]))
            {
                segments.Add(new KitProse(page[from..piece.Index], from));
            }

            var (example, code, language) = (piece.Groups["example"].Value, piece.Groups["code"].Value, piece.Groups["language"].Value);
            var file = piece.Groups["file"].Success ? piece.Groups["file"].Value : null;
            var block = string.Equals(piece.Groups["kind"].Value, "block", StringComparison.Ordinal);
            segments.Add(example.Length == 0 ? new KitCode(code, language, file, from) : new KitLive(example, code, piece.Groups["room"].Value, block, from));
            from = piece.Index + piece.Length;
        }

        if (!string.IsNullOrWhiteSpace(page[from..]))
        {
            segments.Add(new KitProse(page[from..], from));
        }

        return segments;
    }

    // The examples cut the page into stretches: one more of them than there are examples, and the last has none after it. A stretch may be empty.
    internal static IEnumerable<(IReadOnlyList<KitSegment> Blocks, KitLive? Next)> Gaps(IReadOnlyList<KitSegment> segments)
    {
        var run = new List<KitSegment>();
        foreach (var segment in segments)
        {
            if (segment is KitLive live)
            {
                yield return (run, live);
                run = [];
            }
            else
            {
                run.Add(segment);
            }
        }

        yield return (run, null);
    }

    private Component? Prose(string markdown, int at) =>
        string.IsNullOrWhiteSpace(markdown) ? null : Div.Key("text-" + at).Class(Text)[Raw.Value(Beside().Replace(Heading().Replace(Markdig.Markdown.ToHtml(markdown, Pipeline), m => $"<{m.Groups["tag"].Value} id=\"{_ids.Dequeue()}\">"), m => m.Groups["name"].Success ? $"href=\"{Address.Invoke(m.Groups["name"].Value)}\" data-rask-nav" : $"href=\"{Address.Invoke(Name)}{m.Groups["section"].Value}\""))];

    // <!-- example:button-demo --> and the code under it, or a block of code by itself or under the name of its file.
    [GeneratedRegex("^(`(?<file>[\\w.]+)`:\\n\\n|<!-- (?<kind>example|block):(?<example>[\\w-]+)( (?<room>[^>]*?))? -->\\n\\n)?```(?<language>\\w*)\\n(?<code>.*?)\\n```$", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.ExplicitCapture, 2000)]
    private static partial Regex Piece();

    [GeneratedRegex("<(?<tag>h[23])>", RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex Heading();

    [GeneratedRegex("href=\"((?<name>[\\w-]+)\\.md|(?<section>#[\\w-]+))\"", RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex Beside();
}
