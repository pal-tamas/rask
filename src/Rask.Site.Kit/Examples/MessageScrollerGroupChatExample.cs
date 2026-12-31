namespace Rask.Site.Kit;

public sealed partial class MessageScrollerGroupChatExample : Component
{
    private static readonly GroupItem[] Items =
    [
        new("group-1", "Grace", "@mary, the astrophage line keeps matching Venus energy output. Can you check my math?"),
        new("group-2", "Mary (Agent)", "Yes. Confirmed. The curve points to a microorganism harvesting stellar energy and breeding near carbon dioxide. If @rocky agrees, this is the clue we need.", IsAgent: true),
        new("group-3", "Grace", "ping @rocky", ScrollAnchor: true),
        new("group-4", null, "Rocky has joined the chat", ScrollAnchor: true),
        new("group-5", "Rocky", "Amaze. Astrophage eats light, makes heat, goes to carbon dioxide. Rocky has fuel model. Grace is smart."),
    ];

    private int _turn;
    private int _said = 3;

    protected override Component? Render() =>
        Ui.MessageScrollerProvider[
            Div.Class("relative flex flex-col gap-4")[
                Ui.Card.Class("mx-auto h-140 w-full max-w-sm gap-0")[
                    Ui.CardHeader.Class("gap-1 border-b")[
                        Ui.CardTitle["Group Chat"],
                        Ui.CardDescription["A group chat with several participants and an assistant. The Marker is marked as a turn."],
                        Ui.CardAction[
                            Ui.Tooltip[
                                Ui.TooltipTrigger[
                                    Ui.Button.Outline.Icon.Disabled(_said == 3).OnClick(Reset).Aria("label", "Reset conversation")[Lucide.RotateCw]
                                ],
                                Ui.TooltipContent[P["Reset"]]
                            ]
                        ]
                    ],
                    Ui.CardContent.Class("min-h-0 flex-1 p-0")[
                        Ui.MessageScroller.Key(_turn)[
                            Ui.MessageScrollerViewport[
                                Ui.MessageScrollerContent.Class("p-(--card-spacing)")[
                                    Items.Take(_said).Select(static item => item.Sender is null ? Event(item) : Message(item))
                                ]
                            ],
                            Ui.MessageScrollerButton
                        ]
                    ],
                    Ui.CardFooter.Class("flex flex-col items-center gap-2 border-t")[
                        Ui.Button.Secondary.Class("w-full").Disabled(_said == Items.Length).OnClick(() => _said++)[_said == 3 ? "Add Rocky" : "Send Message as Rocky"],
                        P.Class("text-xs text-muted-foreground")[_said == 3 ? "This will create a marker and make it the anchor" : "Now send Rocky's reply into the conversation"]
                    ]
                ],
                Div.Class("mx-auto max-w-sm px-0.5 text-center text-xs text-balance text-muted-foreground")[
                    "When a user joins, a marker is created. ScrollAnchor on the marker marks it as the next turn"
                ]
            ]
        ];

    private void Reset() => (_said, _turn) = (3, _turn + 1);

    private static Component Message(GroupItem item) =>
        Ui.MessageScrollerItem.Key(item.Id).MessageId(item.Id).ScrollAnchor(item.ScrollAnchor)[
            Ui.Message.Align(item.IsMine ? Ui.MessageAlign.End : null)[
                Ui.MessageContent[
                    item.IsMine ? null : Ui.MessageHeader[item.Sender],
                    Ui.Bubble.Variant(item.IsMine ? Ui.BubbleVariant.Muted : item.IsAgent ? Ui.BubbleVariant.Ghost : Ui.BubbleVariant.Tinted)[
                        Ui.BubbleContent[item.Text]
                    ]
                ]
            ]
        ];

    private static Component Event(GroupItem item) =>
        Ui.MessageScrollerItem.Key(item.Id).ScrollAnchor(item.ScrollAnchor)[
            Ui.Marker.Separator[Ui.MarkerContent[item.Text]]
        ];

    private sealed record GroupItem(string Id, string? Sender, string Text, bool IsAgent = false, bool ScrollAnchor = false)
    {
        public bool IsMine => Sender == "Grace";
    }
}
