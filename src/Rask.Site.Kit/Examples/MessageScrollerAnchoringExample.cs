namespace Rask.Site.Kit;

public sealed partial class MessageScrollerAnchoringExample : Component
{
    private static readonly ChatLine[] Script =
    [
        new("anchor-1-user", true, "Can you show me how anchoring behaves when a new prompt starts the turn?"),
        new("anchor-1-assistant", false, "Append the user prompt first, then append the assistant response. With User selected, the prompt settles near the top and the assistant response fills in below it."),
        new("anchor-2-user", true, "What changes when assistant messages are the anchor?"),
        new("anchor-2-assistant", false, "Now each assistant response is the item `MessageScroller` keeps in view. This is useful when the reply is the moment you want readers to land on after each turn."),
        new("anchor-3-user", true, "Can I switch roles and keep adding turns?"),
        new("anchor-3-assistant", false, "Yes. The next appended message with the selected role becomes the anchor, so you can compare user and assistant anchoring without resetting the demo."),
    ];

    private int _sent;

    private string AnchorRole { get; set; } = "user";

    protected override Component? Render() =>
        Div.Class("relative flex flex-col gap-4")[
            Ui.Card.Class("mx-auto h-140 w-full max-w-sm gap-0")[
                Ui.CardHeader.Class("border-b")[
                    Ui.CardTitle["Anchoring Turns"],
                    Ui.CardDescription["Choose which role settles near the top edge."],
                    Ui.CardAction[
                        Ui.Button.Outline.Icon.Disabled(_sent == 0).OnClick(() => _sent = 0).Aria("label", "Reset anchored turns")[Lucide.RotateCw]
                    ]
                ],
                Ui.CardContent.Class("min-h-0 flex-1 overflow-hidden p-0")[
                    _sent == 0
                        ? Ui.Empty.Class("h-full")[
                            Ui.EmptyHeader[
                                Ui.EmptyMedia.Icon[Lucide.MessageCircleDashed],
                                Ui.EmptyTitle["No anchored messages yet"],
                                Ui.EmptyDescription["Send the first message to see the selected role anchor."]
                            ]
                        ]
                        : Ui.MessageScrollerProvider[
                            Ui.MessageScroller[
                                Ui.MessageScrollerViewport[
                                    Ui.MessageScrollerContent.Class("p-(--card-spacing)")[
                                        Script.Take(_sent).Select(message => MessageAnimated.Message(message).ScrollAnchor(message.IsUser == (AnchorRole == "user")).Key(message.Id))
                                    ]
                                ],
                                Ui.MessageScrollerButton
                            ]
                        ]
                ],
                Ui.CardFooter[
                    Ui.ToggleGroup.Bind(() => AnchorRole).AfterBind(_ => _sent = 0).Aria(("label", "Select scroll anchor role"))[
                        Ui.ToggleGroupItem.Value("user").Aria(("label", "Anchor user messages"))["User"],
                        Ui.ToggleGroupItem.Value("assistant").Aria(("label", "Anchor assistant messages"))["Assistant"]
                    ],
                    Ui.Button.Icon.Class("ml-auto").Disabled(_sent == Script.Length).OnClick(() => _sent++)[
                        Lucide.ArrowUp,
                        Span.Class("sr-only")["Send Message"]
                    ]
                ]
            ],
            Div.Class("mx-auto max-w-xs px-0.5 text-center text-xs text-muted-foreground")[
                "Toggle the anchor role, then send messages to compare where turns settle."
            ]
        ];
}
