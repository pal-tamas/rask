namespace Rask.Site.Kit;

public sealed partial class MessageScrollerOpeningPositionExample : Component
{
    private static readonly ChatLine[] Messages =
    [
        new("open-1", true, "This is the first message the user sent in the conversation."),
        new("open-2", false, "Workspace creation rose 8%, but first invite completion only rose 2%."),
        new("open-3", true, "This is the last message the user sent in the conversation."),
        new("open-4", false, "Start with the invite step. Teams are creating workspaces but waiting to add collaborators.\n\nRecommended follow-up:\n\n1. Compare invite drop-off by account size.\n2. Check whether users who skip invites still return within 24 hours.\n3. Review the empty-state copy on the first project screen.\n4. Segment activation by template, since template users may not need invites right away.\n\nIf that pattern holds, the next experiment should make collaboration useful earlier instead of prompting for invites harder."),
    ];

    private readonly Ui.MessageScrollerRef _scroller = new();

    private static readonly string[] Positions = ["start", "end", "last-anchor"];

    private string Position { get; set; } = "last-anchor";

    protected override Component? Render() =>
        Div.Class("relative flex flex-col gap-4")[
            Ui.Card.Class("mx-auto h-140 w-full max-w-sm gap-0")[
                Ui.CardHeader.Class("gap-1 border-b")[
                    Ui.CardTitle["Opening Position"],
                    Ui.CardDescription["Choose where a saved transcript opens."]
                ],
                Ui.CardContent.Class("flex-1 overflow-hidden p-0")[
                    Ui.MessageScrollerProvider.Ref(_scroller).DefaultScrollPosition(Ui.MessageScrollerPosition.LastAnchor)[
                        Ui.MessageScroller[
                            Ui.MessageScrollerViewport[
                                Ui.MessageScrollerContent.Class("p-(--card-spacing)")[
                                    Messages.Select(static message => MessageAnimated.Message(message).Key(message.Id))
                                ]
                            ],
                            Ui.MessageScrollerButton
                        ]
                    ]
                ],
                Ui.CardFooter.Class("flex items-center justify-center border-t")[
                    Ui.Tabs.Bind(() => Position).OnChange(_ => Open()).Class("w-full")[
                        Ui.TabsList.Class("w-full")[
                            Positions.Select(static position => Ui.TabsTrigger.Key(position).Value(position)[position])
                        ]
                    ]
                ]
            ],
            Div.Class("mx-auto max-w-sm px-0.5 text-center text-xs text-muted-foreground")[
                "Toggle the DefaultScrollPosition to see where the transcript starts when you open the thread"
            ]
        ];

    private void Open()
    {
        switch (Position)
        {
            case "start":
                _scroller.ScrollToStart();
                break;
            case "end":
                _scroller.ScrollToEnd();
                break;
            default:
                _scroller.ScrollToMessage("open-3", scrollMargin: 64);
                break;
        }
    }
}
