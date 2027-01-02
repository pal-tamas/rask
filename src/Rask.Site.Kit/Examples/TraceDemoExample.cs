namespace Rask.Site.Kit;

public sealed partial class TraceDemoExample : Component
{
    private const string Reasoning = "CI installs with a frozen lockfile, so the install stops when package.json and pnpm-lock.yaml disagree. I should check what the last commit changed, then reproduce the install.";
    private const string Answer = "The last commit bumped a version in package.json without updating pnpm-lock.yaml, so the frozen install fails. Run pnpm install locally and commit the lockfile.";

    private static readonly CommandRun[] Runs =
    [
        new("pnpm --version", "10.18.0", 700),
        new("git diff --stat HEAD~1 -- package.json pnpm-lock.yaml", " package.json | 2 +-\n 1 file changed, 1 insertion(+), 1 deletion(-)", 900),
        new("pnpm install --frozen-lockfile", "ERR_PNPM_OUTDATED_LOCKFILE  Cannot install with \"frozen-lockfile\" because pnpm-lock.yaml is not up to date with package.json", 1200, HasFailed: true),
    ];

    private static readonly (string Title, string Address)[] Sources =
    [
        ("pnpm install | pnpm.io", "https://pnpm.io/cli/install#--frozen-lockfile"),
        ("Continuous Integration | pnpm.io", "https://pnpm.io/continuous-integration"),
    ];

    private bool? _open;
    private int _reasoned = Reasoning.Length;
    private int _done = Runs.Length;
    private int _answered = Answer.Length;

    private bool IsThinking => _reasoned < Reasoning.Length;

    private bool IsBusy => _answered < Answer.Length;

    protected override Component? Render() =>
        Div.Class("flex min-h-72 w-full max-w-sm flex-col gap-4 py-6 text-sm")[
            Ui.Message.End[
                Ui.MessageContent[
                    Ui.Bubble.End.Muted[
                        Ui.BubbleContent["Why does pnpm install fail in CI?"]
                    ]
                ]
            ],
            Ui.Message[
                Ui.MessageContent.Class("gap-4")[
                    Ui.Trace[
                        Thinking(),
                        Runs.Take(IsThinking ? 0 : _done + 1).Select((run, i) => i < _done ? Ran(run) : Running(run)),
                        _done == Runs.Length ? Used() : null
                    ],
                    _answered == 0 ? null : P[Answer[.._answered]]
                ]
            ],
            IsBusy ? null : Ui.Button.Outline.Sm.Class("mt-auto self-start").OnClick(Replay)["Replay"]
        ];

    private Component Thinking()
    {
        Component line = Ui.TraceLine.Status(IsThinking ? Ui.TraceLineStatus.Running : null)[
            Ui.TraceIcon[IsThinking ? Lucide.LoaderCircle.Class("animate-spin") : Lucide.CircleCheck],
            Ui.TraceTitle[IsThinking ? "Thinking" : "Thought for 5s"]
        ];

        return _reasoned == 0 ? line : Ui.TraceCollapsible.Open(_open ?? IsThinking).OnOpenChange(open => _open = open)[
            Ui.TraceCollapsibleTrigger[line],
            Ui.TraceCollapsibleContent.Class("whitespace-pre-wrap")[Reasoning[.._reasoned]]
        ];
    }

    private static Component Ran(CommandRun run) =>
        Ui.TraceCollapsible.Key(run.Command).Open(run.HasFailed)[
            Ui.TraceCollapsibleTrigger[
                Ui.TraceLine.Status(run.HasFailed ? Ui.TraceLineStatus.Error : null)[
                    Ui.TraceIcon[run.HasFailed ? Lucide.CircleAlert : Lucide.CircleCheck],
                    Ui.TraceTitle[$"{(run.HasFailed ? "Failed to run" : "Ran")} {run.Command}"]
                ]
            ],
            Ui.TraceCollapsibleContent[
                Ui.CodeBlock.Sm.Variant(run.HasFailed ? Ui.CodeBlockVariant.Destructive : null)[
                    Ui.CodeBlockContent.Wrap().Class("max-h-64")[run.Output]
                ]
            ]
        ];

    private static Component Running(CommandRun run) =>
        Ui.TraceLine.Key(run.Command).Status(Ui.TraceLineStatus.Running)[
            Ui.TraceIcon[Lucide.LoaderCircle.Class("animate-spin")],
            Ui.TraceTitle[$"Running {run.Command}"]
        ];

    private Component Used() =>
        Ui.TraceCollapsible.Key("sources")[
            Ui.TraceCollapsibleTrigger[
                Ui.TraceLine.Status(_answered == 0 ? Ui.TraceLineStatus.Running : null)[
                    Ui.TraceIcon[_answered == 0 ? Lucide.LoaderCircle.Class("animate-spin") : Lucide.Globe],
                    Ui.TraceTitle[$"{(_answered == 0 ? "Using" : "Used")} {Sources.Length} sources"]
                ]
            ],
            Ui.TraceCollapsibleContent[
                Ui.Trace[
                    Sources.Select(static source => A.Key(source.Address).Href(source.Address).Target("_blank").Rel("noreferrer")[
                        Ui.TraceLine[
                            Ui.TraceIcon[Lucide.Globe],
                            Ui.TraceTitle[source.Title, Span.Class("sr-only")[" (opens in a new tab)"]],
                            Ui.TraceIcon[Lucide.ArrowUpRight]
                        ]
                    ])
                ]
            ]
        ];

    private async Task Replay()
    {
        (_open, _reasoned, _done, _answered) = (null, 0, 0, 0);
        while (IsThinking)
        {
            await Task.Delay(80);
            _reasoned = Math.Min(Reasoning.Length, _reasoned + 12);
        }

        foreach (var run in Runs)
        {
            await Task.Delay(run.Takes);
            _done++;
        }

        await Task.Delay(1000);
        while (IsBusy)
        {
            _answered = Math.Min(Answer.Length, _answered + 6);
            await Task.Delay(40);
        }
    }

    private sealed record CommandRun(string Command, string Output, int Takes, bool HasFailed = false);
}
