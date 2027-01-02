namespace Rask.Site.Kit;

public sealed partial class CodeBlockStreamingExample : Component
{
    private static readonly StreamedBlock[] Blocks =
    [
        new("hooks/use-debounce.ts", "ts", """
            export function useDebounce<T>(value: T, delay = 300) {
              const [debounced, setDebounced] = React.useState(value)

              React.useEffect(() => {
                const timeout = setTimeout(() => setDebounced(value), delay)
                return () => clearTimeout(timeout)
              }, [value, delay])

              return debounced
            }
            """, LineNumbers: true),
        new(null, "bash", "pnpm dlx shadcn@latest add code-block"),
        new("components/search.tsx", "tsx", """
             export function Search() {
               const [query, setQuery] = React.useState("")
            -  const results = useSearch(query)
            +  const debounced = useDebounce(query, 300)
            +  const results = useSearch(debounced)

               return <SearchResults results={results} />
             }
            """, LineNumbers: true, IsDiff: true),
        new("app/api/chat/route.ts", "ts", """
            import { streamText } from "ai"

            export async function POST(request: Request) {
              const { messages } = await request.json()

              const result = streamText({
                model: "anthropic/claude-sonnet-4.5",
                messages,
              })

              return result.toUIMessageStreamResponse()
            }
            """, LineNumbers: true, Highlighted: 5..9),
        new(".env.local", "bash", "AI_GATEWAY_API_KEY=your-api-key"),
    ];

    private static readonly int Total = Blocks.Sum(static block => block.Code.Length);

    private int _length = Total;

    protected override Component? Render() =>
        Div.Class("flex w-full max-w-md flex-col gap-4")[
            Blocks.Select((block, i) => (Block: block, Start: Blocks.Take(i).Sum(static earlier => earlier.Code.Length)))
                .Where(at => _length > at.Start)
                .Select(at => Streaming(at.Block, at.Block.Code[..Math.Min(at.Block.Code.Length, _length - at.Start)])),
            Ui.Button.Outline.Sm.Class("self-start").Disabled(_length < Total).OnClick(Replay)[
                Lucide.RotateCcw,
                "Replay"
            ]
        ];

    private async Task Replay()
    {
        for (_length = 0; _length < Total; _length = Math.Min(Total, _length + 12))
        {
            await Task.Delay(64);
        }
    }

    private static Component Streaming(StreamedBlock block, string code)
    {
        // A diff row starts with +, - or a space. The marker is not part of the code.
        var rows = code.Split('\n');
        var source = block.IsDiff ? string.Join('\n', rows.Select(static row => row.Length == 0 ? row : row[1..])) : code;

        return Ui.CodeBlock.Key(block.Code)[
            block.Title is null ? null : Ui.CodeBlockHeader[
                Ui.CodeBlockTitle[block.Title],
                Ui.CodeBlockActions[
                    Ui.CodeBlockCopyButton.Value(source).Disabled(code.Length < block.Code.Length)
                ]
            ],
            Ui.CodeBlockContent.LineNumbers(block.LineNumbers)[
                Highlighter.HighlightCode(source, block.Language).Select((line, i) =>
                    Ui.CodeBlockLine.Key(i).Variant(Variant(block, rows.ElementAtOrDefault(i), i))[line])
            ]
        ];
    }

    private static Ui.CodeBlockLineVariant? Variant(StreamedBlock block, string? row, int line) => row switch
    {
        ['+', ..] when block.IsDiff => Ui.CodeBlockLineVariant.Added,
        ['-', ..] when block.IsDiff => Ui.CodeBlockLineVariant.Removed,
        _ => block.Highlighted is { } lines && line >= lines.Start.Value && line < lines.End.Value ? Ui.CodeBlockLineVariant.Highlighted : null,
    };

    private sealed record StreamedBlock(string? Title, string Language, string Code, bool LineNumbers = false, bool IsDiff = false, System.Range? Highlighted = null);
}
