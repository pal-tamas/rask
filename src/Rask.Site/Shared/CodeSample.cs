using ColorCode;
using Rask.Site.Kit;

namespace Rask.Site;

public sealed partial class CodeSample : Component
{
    // The id of the shown source's <code>: the copy button names it (`data-rask-copy`), and the runtime copies its
    // text — the raw source, which the highlighter's spans only wrap — in the click's own call stack.
    private readonly string _sourceId = ElementRef.New().Id;

    // Non-nullable + no initializer + no `required` keyword: the factory generator emits
    // Files as the first required positional parameter (no default), preserving the
    // existing call-site shapes. The CS8618 warning is intentional —
    // Rask's post-render property assignment satisfies Files at runtime. `required` is
    // deliberately omitted to keep `CodeSample(Files: ...)` a plain positional/named argument.
#pragma warning disable CS8618
    public string? Title { get; set; }

    // The demo source files to show, in tab order, as bare embedded-resource leaf names
    // (e.g. ["ElementRefDemo.cs", "ElementRefDemo.ts"]). Each file gets its own tab labelled
    // with the file name; the syntax-highlight language is inferred from the extension. The
    // first file is the active tab. The verbatim text is read on demand via EmbeddedSource so
    // the snippet always compiles and never drifts from what actually runs.
    public IReadOnlyList<string> Files { get; set; }
#pragma warning restore CS8618

    public Component? Result { get; set; }
    public string? Notes { get; set; }

    // The file of the tab the reader chose. By name, never by place: another page's sample takes this one's place in
    // the tree with files of its own, and starts on its first.
    private string? _chosen;

    // What is typed into an example is nobody's work: leaving the page doesn't ask about it, but in the examples of asking.
    private bool IsTriedOut => !Files.Any(static file => file.Contains("ConfirmLeave", StringComparison.Ordinal));

    // The (raw source, ColorCode language, <code> class) tuple for a file. The
    // highlight language is inferred from the file extension; an unknown extension falls back
    // to plain (un-tokenized) text rendered through the Text-encoding code path.
    private static (string Source, ILanguage? Language, string CodeClass) Pane(string file)
    {
        // A file's first line is its first line of code, not the blank one under a stripped header.
        var source = EmbeddedSource.Read(file).TrimStart('\r', '\n');
        var ext = Path.GetExtension(file).ToLowerInvariant();
        var codeClass = ext switch
        {
            ".ts" => "language-typescript",
            ".js" => "language-javascript",
            ".css" => "language-css",
            ".cs" => "language-csharp",
            _ => "language-plaintext",
        };
        return (source, SyntaxHighlighter.LanguageFor(ext), codeClass);
    }

    private Component? TitleLine() => Title is null ? null : H5.Class("mb-0 font-semibold")[Title];

    private Component? NotesLine()
    {
        if (Notes is null)
        {
            return null;
        }

        var spacing = Title is null ? "" : "mt-1";
        return P.Class($"text-zinc-500 dark:text-white/70 text-sm mb-0 {spacing}")[Notes];
    }

    // The header is a strip above the code: the file name, or Flux's small segmented tabs when there are several
    // files, and a ghost button that copies the file shown.
    private Component Header(string shown)
    {
        Component files = Files.Count == 1
            ? Span.Class("sample-code-label truncate font-mono text-xs text-zinc-500 dark:text-white/70")[Files[0]]
            // Flux's scrollable row, faded at the edge it continues past: a second row of tabs on a phone is a
            // second header.
            : Div.Class("min-w-0")[
                Ui.Tabs.Segmented.Size(Ui.TabsSize.Sm)
                    .Scrollable()
                    .ScrollableFade()
                    .Class("sample-tabs")
                    .Value(shown)
                    .OnChange(name => _chosen = name)[
                    Files.Select(file => Ui.Tab.Key(file).Name(file).Class("sample-tab font-mono")[file])
                ]
            ];

        return Div.Class("sample-code-header flex min-h-11 items-center gap-2 border-b border-zinc-200 dark:border-white/10 bg-zinc-50 dark:bg-zinc-900 px-3 py-1.5")[
            files,
            // The framework's copy button, as Ui.Input's copyable field has it: nothing is sent, and the button says
            // `data-copied` for two seconds, which swaps its words for "Copied!".
            Ui.Button.Ghost.Sm
                .Icon(Ui.IconName.ClipboardDocumentCheck)
                .Class("sample-copy ms-auto shrink-0 data-copied:text-green-600 dark:data-copied:text-green-400")
                .Attributes(("data-rask-copy", _sourceId))[
                    // Real text nodes (not a CSS pseudo-element), so the button has an accessible name either way.
                    Span.Class("sample-copy-text in-data-copied:hidden")["Copy"],
                    Span.Class("sample-copied-text hidden in-data-copied:inline")["Copied!"]
            ]
        ];
    }

    protected override Component? Render()
    {
        var shown = _chosen is not null && Files.Contains(_chosen, StringComparer.Ordinal) ? _chosen : Files[0];
        var (activeSource, activeLanguage, codeClass) = Pane(shown);
        // A panel drawn as Flux's card is: hairline border, rounded corners, the overflow clip that keeps the dark
        // code pane inside them. The name stays: five assertions across the unit and browser suites select on it.
        return Div.Class(
            "sample-card mb-4 flex flex-col overflow-hidden rounded-xl border border-zinc-200 dark:border-white/10 bg-white dark:bg-zinc-800 shadow-xs")[
            Title is null && Notes is null
                ? null
                : Div.Class("border-b border-zinc-200 dark:border-white/10 px-5 py-3 font-medium bg-white dark:bg-zinc-800")[
                    TitleLine(),
                    NotesLine()
                ],
            // Stacked, code first: the source pane on top, the live result below (full width). Reads
            // top-to-bottom — the code you'd write, then what it renders — and never squeezes either
            // pane into a narrow column on smaller viewports.
            Div.Class("sample-code-col relative min-w-0")[
                Header(shown),
                // The ground stays the site's ink in both schemes, because the syntax colours in global.css are one
                // palette tuned for it.
                Pre.Class("sample-code m-0 overflow-x-auto rounded-none bg-(--rask-ink) px-5 py-4 text-[0.82rem] leading-relaxed text-[#e7e3ff]")[
                    Code.Id(_sourceId).Class(codeClass)[
                        // A known language is tokenized server-side and injected verbatim, while
                        // an unknown extension falls back to plain, HTML-encoded text.
                        activeLanguage is null
                            ? Text.Value(activeSource.TrimEnd())
                            : Raw.Value(SyntaxHighlighter.Highlight(activeSource, activeLanguage))
                    ]
                ]
            ],
            Div.Class("sample-result-col flex flex-col border-t border-zinc-200 dark:border-white/10 bg-white dark:bg-zinc-800 p-4")[
                // The output side of the pairing: a dot in the brand colour, pulsing unless the visitor asked for
                // less motion, beside a mono label that rhymes with the code header above.
                Div.Class("sample-result-label mb-3 inline-flex items-center gap-2 font-mono text-[0.68rem] uppercase tracking-[0.12em] text-accent-content")[
                    Span.Class("sample-dot size-2 rounded-full bg-accent motion-safe:animate-pulse").Aria("hidden", "true"),
                    "Live result"
                ],
                Div.Class("sample-result-body flex-1").Data(IsTriedOut ? [("rask-unguarded", "")] : [])[Result ?? null]
            ]
        ];
    }
}
