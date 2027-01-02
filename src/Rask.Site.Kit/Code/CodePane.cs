namespace Rask.Site.Kit;

/// <summary>Code to read: coloured, copied by a press, and with no line cut. Every sample of the site is shown in it.</summary>
/// <example>
///     <code><![CDATA[
/// CodePane.Source("Ui.Button[\"Save\"]")
/// CodePane.Source(text).Title("TodosPage.cs")
///     ]]></code>
/// </example>
public sealed partial class CodePane : Component
{
    private readonly string _id = ElementRef.New().Id;

    /// <summary>The code.</summary>
    public required string Source { get; set; }

    /// <summary>Its language as a Markdown fence names it, or a file's ending: <c>csharp</c>, <c>bash</c>, <c>.ts</c>. C# when unset.</summary>
    public string? Language { get; set; }

    /// <summary>What stands over it: a file's name.</summary>
    public string? Title { get; set; }

    /// <summary>Whether it stands in a box of somebody else's, under what the code draws: a line over it, no frame, and a height it scrolls in.</summary>
    public bool? IsUnder { get; set; }

    /// <summary>Whether each line is drawn after a <c>$</c>, as a shell's commands are; the mark is the page's and is not copied.</summary>
    public bool? IsPrompt { get; set; }

    /// <summary>Whether long code scrolls in the pane, so that the text goes on beneath it.</summary>
    public bool? IsLow { get; set; }

    private string? High => (IsUnder, IsLow) switch { (true, _) => "max-h-96", (_, true) => "max-h-[36rem]", _ => null };

    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Class("relative overflow-hidden bg-muted/40 text-sm", IsUnder == true ? "border-t" : "rounded-xl border", IsPrompt == true ? "prompt" : null).Data("slot", "code")[
            Title is null ? null : Div.Class("flex h-10 items-center border-b px-4 font-mono text-xs text-muted-foreground")[Title],
            Ui.Button.Ghost.IconSm.Class("absolute top-1 right-1 z-10 bg-background/60 backdrop-blur-sm").Aria("label", "Copy the code").Data("rask-copy", _id)[Markup.Span.Class("ci")],
            Pre.Class("overflow-auto py-3.5 font-mono text-[0.8125rem] leading-6", High).TabIndex(0)[
                Markup.Code.Id(_id).Class("block")[Raw.Value(CodeLines.Of(Source, Language ?? "csharp"))]
            ]
        ];
}
