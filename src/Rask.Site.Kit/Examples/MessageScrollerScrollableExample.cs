namespace Rask.Site.Kit;

public sealed partial class MessageScrollerScrollableExample : Component
{
    private static readonly ChatLine[] Messages =
    [
        .. Enumerable.Range(0, 12).Select(static i => new ChatLine($"scrollable-{i + 1}", i % 2 == 0, i % 2 == 0
            ? $"Review scroll checkpoint {i + 1}."
            : $"Checkpoint {i + 1} is synced. The scrollable hook updates as the viewport moves.\n\nWhen the reader is at the first message, the footer should only point them down. Once they move into the middle of the transcript, it should explain that both directions are available.\n\nAt the latest message, the footer should switch again and only point them back up.")),
    ];

    private Ui.MessageScrollerScrollable _scrollable = new(false, false);

    private string Status => _scrollable switch
    {
        (true, true) => "You can scroll both ways.",
        (false, true) => "You are at the top. You can only scroll down.",
        (true, false) => "You are at the bottom. You can only scroll up.",
        _ => "All messages fit in the viewport.",
    };

    protected override Component? Render() =>
        Div.Class("mx-auto flex w-full max-w-sm flex-col gap-4")[
            Ui.Card.Class("h-140 w-full gap-0 overflow-hidden")[
                Ui.CardHeader.Class("gap-1 border-b")[
                    Ui.CardTitle["Scroll Status"],
                    Ui.CardDescription["Where the reader can go scroll to based on current scroll position."]
                ],
                Ui.MessageScrollerProvider.DefaultScrollPosition(Ui.MessageScrollerPosition.Start).OnScrollableChange(scrollable => _scrollable = scrollable)[
                    Ui.CardContent.Class("flex-1 overflow-hidden p-0")[
                        Ui.MessageScroller[
                            Ui.MessageScrollerViewport[
                                Ui.MessageScrollerContent.Class("gap-4 p-(--card-spacing)")[
                                    Messages.Select(static message => MessageAnimated.Message(message).Key(message.Id))
                                ]
                            ],
                            Ui.MessageScrollerButton
                        ]
                    ],
                    Ui.CardFooter.Class("justify-center border-t text-center text-sm text-muted-foreground")[Status]
                ]
            ],
            Div.Class("px-0.5 text-center text-xs text-muted-foreground")["Scroll the transcript to see the footer update."]
        ];
}
