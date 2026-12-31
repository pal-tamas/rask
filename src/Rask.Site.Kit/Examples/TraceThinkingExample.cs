namespace Rask.Site.Kit;

public sealed partial class TraceThinkingExample : Component
{
    private const string Reasoning = "The build log shows install and compile finish in under a minute. Image optimization takes almost four, and it reruns on every deploy because the cache key includes the commit hash.";
    private const string Answer = "Image optimization is the bottleneck. Key its cache on the lockfile and the image directory instead of the commit hash.";

    private bool _isAsked;
    private bool? _open;
    private int _reasoned;
    private int _answered;

    private bool IsThinking => _isAsked && _reasoned < Reasoning.Length;

    private bool IsBusy => _isAsked && _answered < Answer.Length;

    protected override Component? Render() =>
        Div.Class("flex min-h-72 w-full max-w-sm flex-col gap-4 py-6 text-sm")[
            !_isAsked ? null : Ui.Message.End[
                Ui.MessageContent[
                    Ui.Bubble.End.Muted[
                        Ui.BubbleContent["Why is the checkout deploy so slow?"]
                    ]
                ]
            ],
            !_isAsked ? null : Ui.Message[
                Ui.MessageContent.Class("gap-4")[
                    Ui.Trace[Thinking()],
                    _answered == 0 ? null : P[Answer[.._answered]]
                ]
            ],
            IsBusy ? null : Ui.Button.Outline.Sm.Class("mt-auto self-start").OnClick(Send)[_isAsked ? "Reset" : "Send message"]
        ];

    private Component Thinking()
    {
        Component line = Ui.TraceLine.Status(IsThinking ? Ui.TraceLineStatus.Running : null)[
            Ui.TraceIcon[Lucide.Brain],
            Ui.TraceTitle[IsThinking ? "Thinking" : "Thought"]
        ];

        return _reasoned == 0 ? line : Ui.TraceCollapsible.Open(_open ?? IsThinking).OnOpenChange(open => _open = open)[
            Ui.TraceCollapsibleTrigger[line],
            Ui.TraceCollapsibleContent.Class("whitespace-pre-wrap")[Reasoning[.._reasoned]]
        ];
    }

    private async Task Send()
    {
        (_open, _reasoned, _answered) = (null, 0, 0);
        _isAsked = !_isAsked;
        if (!_isAsked)
        {
            return;
        }

        while (_reasoned < Reasoning.Length)
        {
            await Task.Delay(60);
            _reasoned = Math.Min(Reasoning.Length, _reasoned + 6);
        }

        await Task.Delay(400);
        while (_answered < Answer.Length)
        {
            _answered = Math.Min(Answer.Length, _answered + 6);
            await Task.Delay(40);
        }
    }
}
