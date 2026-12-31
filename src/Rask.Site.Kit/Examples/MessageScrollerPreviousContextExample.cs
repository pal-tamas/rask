namespace Rask.Site.Kit;

public sealed partial class MessageScrollerPreviousContextExample : Component
{
    private readonly ChatScript _chat = new(
        new("context-1", true, "I'm building a chat for our app and the scroll behavior is driving me nuts. Every time the AI streams a reply, the whole thread jumps around."),
        new("context-2", false, "That's the classic streaming scroll problem. Wrap your message list in `MessageScroller` and turn on `autoScroll` — the viewport pins to the bottom as tokens arrive, so users always see the latest text land in place.\n\nThe important part: it only auto-scrolls while the reader is already at the bottom. The moment they scroll up to read something earlier, auto-scroll backs off and their position is preserved. You get smooth streaming without fighting the user's intent."),
        new("context-3", true, "Okay, but when someone sends a new message the view still feels jarring — like the whole conversation reloads from the top."),
        new("context-4", false, "MessageScrollerItem fixes that with turn anchoring. Set `scrollAnchor` on the turn that should settle near the top instead of blindly snapping to the document bottom.\n\nIt also leaves a small peek of the previous exchange visible above the anchor, so context isn't lost. The reply starts in view without that disorienting jump you get from a plain overflow container."),
        new("context-5", true, "And if they've scrolled up to re-read an older answer? I don't want to yank them back down."),
        new("context-6", false, "You won't. Auto-scroll only runs when the viewport is already pinned to the bottom, so scrolling up is a deliberate opt-out — their place in the thread stays put even as new tokens keep arriving below.\n\nWhen there is content they haven't seen yet, `MessageScrollerButton` appears at the bottom of the viewport. One tap jumps them back to the newest message and re-engages auto-scroll. Same pattern as Slack or iMessage: quiet when you're caught up, helpful when you're not."),
        new("context-7", true, "Last one — does this work with assistive tech?"),
        new("context-8", false, "`MessageScrollerContent` sets `role=\"log\"` and `aria-relevant=\"additions\"` by default, so screen readers announce new messages as they stream in.\n\nThe scroll button is a real `<button>` with an sr-only label, and it's removed from the tab order when you're already at the bottom — no ghost focus stops."));

    private int _turn;

    private int Peek { get; set; } = 64;

    protected override Component? Render() =>
        Ui.MessageScrollerProvider.Key(_turn).ScrollMargin(24).ScrollPreviousItemPeek(Peek)[
            Div.Class("relative flex flex-col gap-4")[
                Ui.Card.Class("mx-auto h-140 w-full max-w-sm gap-0")[
                    Ui.CardHeader.Class("gap-1 border-b")[
                        Ui.CardTitle["Keeping Context Visible"],
                        Ui.CardDescription["New turns keep part of the previous reply in view."],
                        Ui.CardAction[
                            Ui.Tooltip[
                                Ui.TooltipTrigger[
                                    Ui.Button.Outline.Icon.Disabled(_chat.IsBusy).OnClick(Reset).Aria("label", "Reset context example")[Lucide.RotateCw]
                                ],
                                Ui.TooltipContent[P["Reset"]]
                            ]
                        ]
                    ],
                    Ui.CardContent.Class("flex-1 overflow-hidden p-0")[
                        _chat.Messages.Count == 0
                            ? Ui.Empty.Class("h-full")[
                                Ui.EmptyHeader[
                                    Ui.EmptyMedia.Icon[Lucide.MessageCircleDashed],
                                    Ui.EmptyTitle["Morning, shadcn!"],
                                    Ui.EmptyDescription["What are we working on today? Press send to start a new conversation"]
                                ]
                            ]
                            : Ui.MessageScroller[
                                Ui.MessageScrollerViewport[
                                    Ui.MessageScrollerContent.Class("p-(--card-spacing)").Aria("busy", _chat.IsBusy ? "true" : "false")[
                                        _chat.Messages.Select(static message => MessageAnimated.Message(message).Key(message.Id))
                                    ]
                                ],
                                Ui.MessageScrollerButton
                            ]
                    ],
                    Ui.CardFooter.Class("flex-col gap-2")[
                        Ui.InputGroup[
                            Div.Class("h-14 w-full px-3 py-2.5")[
                                Span.Class("line-clamp-2 opacity-60 data-[status=ready]:opacity-100").Data("status", _chat.IsBusy ? "streaming" : "ready")[
                                    _chat.Next is { } next ? next.Text : Span.Class("text-muted-foreground")["No messages queued. Reset the conversation."]
                                ]
                            ],
                            Ui.InputGroupAddon.BlockEnd.Class("pt-1")[
                                Ui.DropdownMenu[
                                    Ui.DropdownMenuTrigger[
                                        Ui.InputGroupButton.Outline.IconSm.Aria("label", "Add files")[Lucide.Plus]
                                    ],
                                    Ui.DropdownMenuContent.Align(Ui.Align.Start).Side(Ui.Side.Top).Class("w-44")[
                                        Ui.DropdownMenuItem[Lucide.Paperclip, "Add Photos & Files"],
                                        Ui.DropdownMenuSeparator,
                                        Ui.DropdownMenuItem[Lucide.Image, "Create Image"],
                                        Ui.DropdownMenuItem[Lucide.Telescope, "Deep Research"],
                                        Ui.DropdownMenuItem[Lucide.Globe, "Web Search"]
                                    ]
                                ],
                                Div.Class("flex w-28 items-center gap-2")[
                                    Span.Class("text-xs text-muted-foreground tabular-nums")[$"{Peek}px"],
                                    Ui.Slider.Bind(() => Peek).Live().Min(64).Max(128).Step(1).Disabled(_chat.IsBusy).Aria(("label", "Previous context peek"))
                                ],
                                Ui.InputGroupButton.Default.IconSm.Class("ml-auto").Disabled(_chat.Next is null || _chat.IsBusy).OnClick(Send)[
                                    Lucide.ArrowUp,
                                    Span.Class("sr-only")["Send"]
                                ]
                            ]
                        ]
                    ]
                ],
                Div.Class("px-0.5 text-center text-xs text-muted-foreground")["Adjust the slider and send. Observe the previous message peak"]
            ]
        ];

    private void Reset()
    {
        _chat.Reset();
        Peek = 64;
        _turn++;
    }

    private async Task Send()
    {
        await foreach (var _ in _chat.Send())
        {
            // Drawn after each wait.
        }
    }
}
