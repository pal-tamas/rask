namespace Rask.Site.Kit;

public sealed partial class TraceToolCallsExample : Component
{
    private const string Answer = "Node 24 and npm 11 are installed. pnpm is not.";

    private static readonly CommandRun[] Runs =
    [
        new("node --version", "v24.18.0"),
        new("npm --version", "11.6.2"),
        new("pnpm --version", "command not found: pnpm", HasFailed: true),
    ];

    private bool _isAsked;
    private int _done;
    private int _answered;

    private bool IsBusy => _isAsked && _answered < Answer.Length;

    protected override Component? Render() =>
        Div.Class("flex min-h-72 w-full max-w-sm flex-col gap-4 py-6 text-sm")[
            !_isAsked ? null : Ui.Message.End[
                Ui.MessageContent[
                    Ui.Bubble.End.Muted[
                        Ui.BubbleContent["Which package managers are installed?"]
                    ]
                ]
            ],
            !_isAsked ? null : Ui.Message[
                Ui.MessageContent.Class("gap-4")[
                    Ui.Trace[
                        Runs.Take(_done + 1).Select((run, i) => i < _done ? Ran(run) : Running(run))
                    ],
                    _answered == 0 ? null : P[Answer[.._answered]]
                ]
            ],
            IsBusy ? null : Ui.Button.Outline.Sm.Class("mt-auto self-start").OnClick(Send)[_isAsked ? "Reset" : "Send message"]
        ];

    private static Component Ran(CommandRun run) =>
        Ui.TraceCollapsible.Key(run.Command)[
            Ui.TraceCollapsibleTrigger[
                Ui.TraceLine.Status(run.HasFailed ? Ui.TraceLineStatus.Error : null)[
                    Ui.TraceIcon[Lucide.Terminal],
                    Ui.TraceTitle[$"{(run.HasFailed ? "Failed to run" : "Ran")} {run.Command}"]
                ]
            ],
            Ui.TraceCollapsibleContent[
                Ui.CodeBlock.Sm[
                    Ui.CodeBlockContent.Wrap().Class("max-h-64")[run.Output]
                ]
            ]
        ];

    private static Component Running(CommandRun run) =>
        Ui.TraceLine.Key(run.Command).Status(Ui.TraceLineStatus.Running)[
            Ui.TraceIcon[Lucide.Terminal],
            Ui.TraceTitle[$"Running {run.Command}"]
        ];

    private async Task Send()
    {
        (_done, _answered) = (0, 0);
        _isAsked = !_isAsked;
        if (!_isAsked)
        {
            return;
        }

        while (_done < Runs.Length)
        {
            await Task.Delay(900);
            _done++;
        }

        while (_answered < Answer.Length)
        {
            _answered = Math.Min(Answer.Length, _answered + 6);
            await Task.Delay(40);
        }
    }

    private sealed record CommandRun(string Command, string Output, bool HasFailed = false);
}
