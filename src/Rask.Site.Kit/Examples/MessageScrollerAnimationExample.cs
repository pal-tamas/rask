namespace Rask.Site.Kit;

public sealed partial class MessageScrollerAnimationExample : Component
{
    private static readonly (string Id, string Name, string Classes)[] Animations =
    [
        ("fade", "Fade", "fade-in duration-200"),
        ("slide-up", "Slide Up", "fade-in slide-in-from-bottom-2.5 duration-300"),
        ("slide-side", "Slide Side", "fade-in slide-in-from-right-4.5 duration-300"),
        ("pop", "Pop", "fade-in zoom-in-94 slide-in-from-bottom-1.5 duration-200 origin-bottom-right"),
        ("spring-bounce", "Spring Bounce", "fade-in zoom-in-96 slide-in-from-bottom-3 duration-300 ease-[cubic-bezier(0.34,1.56,0.64,1)]"),
        ("blur-fade", "Blur Fade", "fade-in blur-in-sm slide-in-from-bottom-1.5 duration-300"),
        ("scale-fade", "Scale Fade", "fade-in zoom-in-98 duration-200"),
    ];

    private readonly ChatScript _chat = new(
        new("animation-1", true, "Can user messages pop in like iMessage without breaking anchoring?"),
        new("animation-2", false, "Yes. Animate the user row with transform and opacity, and let the assistant response stream normally below it.\n\nThat keeps the row measurement predictable while still giving the newly sent bubble a more tactile entrance."),
        new("animation-3", true, "What makes the animation feel more like iMessage?"),
        new("animation-4", false, "Use a quick spring from the trailing edge: a little scale, a small upward move, and no layout animation.\n\nThe bubble feels tactile, but the measured row stays predictable, so anchoring and auto-scroll do not have to fight a changing layout."),
        new("animation-5", true, "Can I switch between presets while testing the same thread?"),
        new("animation-6", false, "Yes. Keep the conversation in place while you change the preset, then send the next message to compare the new entrance against the same context.\n\nThat makes it easier to judge the difference between a subtle fade, a snappy pop, and a more dramatic 3D tilt without rebuilding the scenario each time."));

    private string Preset { get; set; } = "fade";

    protected override Component? Render() =>
        Div.Class("relative flex flex-col gap-4")[
            Ui.Card.Class("mx-auto h-140 w-full max-w-sm gap-0")[
                Ui.CardHeader.Class("border-b")[
                    Ui.CardTitle["Animation"],
                    Ui.CardDescription["Choose how user messages are animated when they are added to the conversation."],
                    Ui.CardAction.Class("flex items-center gap-2")[
                        Ui.Button.Outline.Icon.Disabled(_chat.Messages.Count == 0 || _chat.IsBusy).OnClick(_chat.Reset).Aria("label", "Reset animated messages")[Lucide.RotateCw]
                    ]
                ],
                Ui.CardContent.Class("min-h-0 flex-1 overflow-hidden p-0")[
                    _chat.Messages.Count == 0
                        ? Ui.Empty.Class("h-full")[
                            Ui.EmptyHeader[
                                Ui.EmptyMedia.Icon[Lucide.MessageCircleDashed],
                                Ui.EmptyTitle["No Messages Yet"],
                                Ui.EmptyDescription["Click the button below to send the first message."]
                            ]
                        ]
                        : Ui.MessageScrollerProvider[
                            Ui.MessageScroller[
                                Ui.MessageScrollerViewport[
                                    Ui.MessageScrollerContent.Class("p-(--card-spacing)").Aria("busy", _chat.IsBusy ? "true" : "false")[
                                        _chat.Messages.Select(message => MessageAnimated.Message(message).Animation(Animations.First(one => one.Id == Preset).Classes).Key(message.Id))
                                    ]
                                ],
                                Ui.MessageScrollerButton
                            ]
                        ]
                ],
                Ui.CardFooter.Class("border-t")[
                    Ui.Select.Bind(() => Preset)[
                        Ui.SelectTrigger.Aria(("label", "Animation preset"))[Ui.SelectValue],
                        Ui.SelectContent.Align(Ui.Align.Start).Side(Ui.Side.Top)[
                            Ui.SelectGroup[Animations.Select(static one => Ui.SelectItem.Key(one.Id).Value(one.Id)[one.Name])]
                        ]
                    ],
                    Ui.Button.Icon.Class("ml-auto").Disabled(_chat.Next is null || _chat.IsBusy).OnClick(Send)[
                        Lucide.ArrowUp,
                        Span.Class("sr-only")["Send Message"]
                    ]
                ]
            ],
            Div.Class("mx-auto max-w-sm px-0.5 text-center text-xs text-balance text-muted-foreground")["Select an animation then click send to see it in action."]
        ];

    private async Task Send()
    {
        await foreach (var _ in _chat.Send())
        {
            // Drawn after each wait.
        }
    }
}
