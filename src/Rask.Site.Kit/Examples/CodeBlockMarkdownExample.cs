namespace Rask.Site.Kit;

public sealed partial class CodeBlockMarkdownExample : Component
{
    private const string Response = """
        Wrap the value in a `useDebounce` hook. It returns the latest value once it stops changing for `delay` milliseconds.

        ```tsx
        export function useDebounce<T>(value: T, delay = 300) {
          const [debounced, setDebounced] = React.useState(value)

          React.useEffect(() => {
            const timeout = setTimeout(() => setDebounced(value), delay)
            return () => clearTimeout(timeout)
          }, [value, delay])

          return debounced
        }
        ```

        Pass the debounced value to your fetch instead of the raw input.
        """;

    private int _length = Response.Length;

    protected override Component? Render() =>
        Div.Class("flex min-h-112 w-full max-w-md flex-col gap-4 py-6 text-sm")[
            Ui.Message.End[
                Ui.MessageContent[
                    Ui.Bubble.End.Muted[
                        Ui.BubbleContent["How do I debounce a search input in React?"]
                    ]
                ]
            ],
            Ui.Message[
                Ui.MessageContent[Markdown(Response[.._length])]
            ],
            _length < Response.Length ? null : Ui.Button.Outline.Sm.Class("mt-auto self-start").OnClick(Replay)["Replay"]
        ];

    private async Task Replay()
    {
        for (_length = 0; _length < Response.Length; _length = Math.Min(Response.Length, _length + 8))
        {
            await Task.Delay(60);
        }
    }

    // What stands between two fences is code; the last one is still being written while its closing fence has not arrived.
    private static IEnumerable<Component?> Markdown(string text)
    {
        var pieces = text.Split("```");
        return pieces.Select((piece, i) => i % 2 == 0
            ? Div.Key(i)[piece.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(static (words, at) => P.Key(at)[Inline(words)])]
            : Fence(piece, isOpen: i == pieces.Length - 1, i));
    }

    private static IEnumerable<Component?> Inline(string words) => words.Split('`').Select(static (piece, i) => i % 2 == 0
        ? (Component)piece
        : Markup.Code.Class("rounded-sm bg-muted px-1 py-0.5 font-mono text-[0.9em]")[piece]);

    private static Component Fence(string fence, bool isOpen, int key)
    {
        var (language, code) = fence.Split('\n', 2) is [var first, var rest] ? (first, rest.TrimEnd('\n')) : (fence, "");
        return Ui.CodeBlock.Key(key)[
            Ui.CodeBlockHeader[
                Ui.CodeBlockTitle[language.Length == 0 ? "text" : language],
                Ui.CodeBlockActions[
                    Ui.CodeBlockCopyButton.Value(code).Disabled(isOpen)
                ]
            ],
            Ui.CodeBlockContent[
                Highlighter.HighlightCode(code, language).Select((line, i) => Ui.CodeBlockLine.Key(i)[line])
            ]
        ];
    }
}
