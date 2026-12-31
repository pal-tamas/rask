namespace Rask.Site.Kit;

public sealed partial class MessageScrollerCommandsExample : Component
{
    private static readonly ChatLine[] Messages =
    [
        new("command-activation", true, "We're seeing activation dip after workspace creation. Can you help me find the likely step?"),
        new("command-2", false, "The sharpest drop is between creating the workspace and inviting the first teammate.\n\nWorkspace creation is still healthy, but the invite step is where users pause. That suggests the product is asking for collaboration before the user has enough confidence in the workspace."),
        new("command-compare", true, "What should I compare before we change the onboarding flow?"),
        new("command-4", false, "Compare three cohorts:\n\n1. Users who choose a template before inviting teammates.\n2. Users who start from a blank workspace.\n3. Users who skip invites and return within 24 hours.\n\nIf template users invite faster, the fix is probably better first-run guidance rather than a louder invite prompt."),
        new("command-experiment", true, "Can you turn that into an experiment?"),
        new("command-6", false, "Yes. Create a variant that shows a short checklist after workspace creation:\n\n- Pick a template.\n- Add one project detail.\n- Invite a teammate when the workspace has context.\n\nMeasure first invite completion, 24-hour return rate, and whether teams create a second project."),
        new("command-risk", true, "What's the risk if we delay the invite prompt?"),
        new("command-8", false, "The main risk is reducing team creation for accounts that already know who they want to invite.\n\nTo protect that path, keep the invite action visible in the header and only change the primary empty-state guidance. That gives confident teams a direct route without forcing uncertain users through the invite step too early."),
    ];

    private readonly Ui.MessageScrollerRef _scroller = new();

    protected override Component? Render() =>
        Ui.MessageScrollerProvider.Ref(_scroller)[
            Div.Class("relative flex flex-col gap-4")[
                Ui.Card.Class("mx-auto h-140 w-full max-w-sm gap-0")[
                    Ui.CardHeader.Class("gap-1 border-b")[
                        Ui.CardTitle["Commands"],
                        Ui.CardDescription["Drive the transcript from outside."],
                        Ui.CardAction[
                            Ui.DropdownMenu[
                                Ui.DropdownMenuTrigger[Ui.Button.Secondary["Jump to..."]],
                                Ui.DropdownMenuContent.Align(Ui.Align.End).Side(Ui.Side.Bottom).Class("w-64")[
                                    Ui.DropdownMenuGroup[
                                        Ui.DropdownMenuLabel["Conversations"],
                                        Messages.Where(static message => message.IsUser).Select(message =>
                                            Ui.DropdownMenuItem.Key(message.Id).OnClick(() => _scroller.ScrollToMessage(message.Id, smooth: true))[
                                                Span.Class("line-clamp-1 min-w-0")[message.Text.Length > 42 ? message.Text[..39] + "..." : message.Text]
                                            ])
                                    ]
                                ]
                            ]
                        ]
                    ],
                    Ui.CardContent.Class("flex-1 overflow-hidden p-0")[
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
                Div.Class("mx-auto max-w-sm px-0.5 text-center text-xs text-balance text-muted-foreground")[
                    "Use the controls to jump to any message in the conversation."
                ]
            ]
        ];
}
