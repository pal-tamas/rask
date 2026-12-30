using System.Text.RegularExpressions;
using Markdig;

namespace Parcels.Docs;

/// <summary>A page of the kit, from its Markdown: the text, and each example running over its code.</summary>
[Route("/docs/{Name}")]
public sealed partial class DocPage : Component
{
    private static readonly MarkdownPipeline Markdown = new MarkdownPipelineBuilder().UsePipeTables().Build();

    public required string Name { get; set; }

    protected override Component? Render()
    {
        using var file = typeof(DocPage).Assembly.GetManifestResourceStream($"kit/{Name}.md");
        if (file is null)
        {
            return P["No page of that name."];
        }

        // <!-- example:button-demo --> and the code under it.
        var pieces = Regex.Split(new StreamReader(file).ReadToEnd(), @"^<!-- (example|block):([\w-]+) -->\n\n```csharp\n(.*?)\n```$", RegexOptions.Multiline | RegexOptions.Singleline);
        return Main.Class("mx-auto flex max-w-3xl flex-col gap-6 p-4 md:p-6")[
            Enumerable.Range(0, (pieces.Length + 3) / 4).SelectMany(i => (Component?[])[
                Div.Key("text-" + i).Class("doc-text")[Raw.Value(Markdig.Markdown.ToHtml(pieces[i * 4], Markdown))],
                i * 4 + 1 < pieces.Length ? DocExample.Key("example-" + i).IsBlock(pieces[i * 4 + 1] == "block").Name(pieces[i * 4 + 2]).Code(pieces[i * 4 + 3]) : null])
        ];
    }
}

/// <summary>An example over its code. One that fills a page of its own stands in a frame.</summary>
public sealed partial class DocExample : Component
{
    public required string Name { get; set; }
    public required string Code { get; set; }
    public bool IsBlock { get; set; }

    protected override Component? Render() =>
        Div.Class("overflow-hidden rounded-xl border")[
            IsBlock
                ? Iframe.Src("/view/" + Name).Title(Name).Class("h-150 w-full")
                : Div.Class("flex min-h-72 items-center justify-center p-4 sm:p-10").Data("example", Name)[DocExampleOf.Name(Name)],
            Pre.Class("max-h-96 overflow-auto border-t bg-muted p-4 font-mono text-sm")[Markup.Code[Code]]];
}

/// <summary>An example alone: what the frame of a page shows.</summary>
[Route("/view/{Name}")]
public sealed partial class DocView : Component
{
    public required string Name { get; set; }

    protected override Component? Render() => Div.Data("example", Name)[DocExampleOf.Name(Name)];
}
