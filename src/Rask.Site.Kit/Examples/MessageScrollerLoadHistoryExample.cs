namespace Rask.Site.Kit;

public sealed partial class MessageScrollerLoadHistoryExample : Component
{
    private const int AtFirst = 5;

    private static readonly ChatLine[] History =
    [
        new("history-1", true, "Can you summarize the incident channel?"),
        new("history-2", false, "The first alert was a delayed export job. It started backing up around 09:42 UTC and triggered the warning once the retry queue crossed the threshold.\n\nNo customer-facing checkout paths were affected, but exports for larger workspaces were running about 12 minutes behind."),
        new("history-3", true, "Was checkout affected?"),
        new("history-4", false, "No checkout errors were reported. Payment authorization, order creation, and confirmation emails stayed inside their normal latency bands.\n\nThe only elevated metric was export queue depth, which maps to analytics downloads instead of checkout."),
        new("history-5", true, "What changed in the last deploy?"),
        new("history-6", false, "Only the export queue worker changed. The deploy moved large CSV jobs onto the shared retry policy, which made each failed attempt hold a worker slot longer than before.\n\nThe app deploy did not include checkout, pricing, or billing API changes."),
        new("history-7", true, "Do we need to roll back?"),
        new("history-8", false, "Not yet. Queue depth is recovering after we reduced retry concurrency, and the oldest pending job is now under five minutes old.\n\nKeep rollback ready if the queue starts climbing again, but the current trend points toward recovery."),
        new("history-9", true, "Keep watching for customer-visible issues."),
        new("history-10", false, "I will watch the queue and support tags for another 15 minutes. I am tracking export failures, delayed download requests, and any support thread that mentions missing reports.\n\nIf those stay quiet through the next batch window, we can close this as an internal degradation."),
    ];

    private int _turn;
    private int _shown = AtFirst;

    private bool CanLoad => _shown < History.Length;

    protected override Component? Render() =>
        Ui.MessageScrollerProvider[
            Div.Class("relative flex flex-col gap-4")[
                Ui.Card.Class("mx-auto h-140 w-full max-w-sm gap-0")[
                    Ui.CardHeader.Class("gap-1 border-b")[
                        Ui.CardTitle["Load History"],
                        Ui.CardDescription["Prepended messages keep your place."],
                        Ui.CardAction[
                            Ui.Tooltip[
                                Ui.TooltipTrigger[
                                    Ui.Button.Outline.Icon.Disabled(_shown == AtFirst).OnClick(Reset).Aria("label", "Reset loaded messages")[Lucide.RotateCw]
                                ],
                                Ui.TooltipContent[P["Reset"]]
                            ]
                        ]
                    ],
                    Ui.CardContent.Class("flex-1 overflow-hidden p-0")[
                        Ui.MessageScroller.Key(_turn)[
                            Ui.MessageScrollerViewport[
                                Ui.MessageScrollerContent.Class("p-(--card-spacing)")[
                                    History.TakeLast(_shown).Select(static message => MessageAnimated.Message(message).ScrollAnchor(false).Key(message.Id)),
                                    Ui.MessageScrollerItem.Key("end")[
                                        Ui.Marker.Separator[Ui.MarkerContent["End of Conversation"]]
                                    ]
                                ]
                            ],
                            Ui.MessageScrollerButton
                        ]
                    ],
                    Ui.CardFooter.Class("flex flex-col items-center gap-2 border-t")[
                        Ui.Button.Secondary.Class("w-full").Disabled(!CanLoad).OnClick(Load)[CanLoad ? "Load History" : "History Loaded"],
                        P.Class("text-xs text-muted-foreground")["Restore earlier messages while keeping your place."]
                    ]
                ],
                Div.Class("mx-auto max-w-sm px-0.5 text-center text-xs text-balance text-muted-foreground")["Click Load History to load the entire conversation"]
            ]
        ];

    private void Reset() => (_shown, _turn) = (AtFirst, _turn + 1);

    private void Load()
    {
        _shown = History.Length;
        Toast.Show("Scroll up to see earlier messages.").Heading("History loaded");
    }
}
