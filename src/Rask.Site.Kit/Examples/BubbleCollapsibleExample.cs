namespace Rask.Site.Kit;

public sealed partial class BubbleCollapsibleExample : Component
{
    private const int PreviewLength = 180;

    private const string Whole = """
        The accessibility review found two focus states that were visually too subtle in dark mode.

        I checked the dialog, menu, and drawer paths because each one renders focusable controls inside a layered surface.

        The dialog and drawer are fine. The menu needs the hover and focus tokens split so keyboard focus stays visible when the pointer is not involved.

        I also recommend keeping the change in the style file instead of the primitive so the other themes can choose their own focus treatment later.
        """;

    private bool _isOpen;

    protected override Component? Render() =>
        Div.Class("flex w-full max-w-sm flex-col gap-8 py-12")[
            Ui.Bubble.Muted[
                Ui.BubbleContent["How can I help you today?"]
            ],
            Ui.Bubble.Muted.End[
                Ui.BubbleContent.Class("whitespace-pre-line")[
                    Ui.Collapsible.Open(_isOpen).OnOpenChange(open => _isOpen = open)[
                        Div[_isOpen ? Whole : Whole[..PreviewLength] + "..."],
                        Ui.CollapsibleTrigger[
                            Ui.Button.Link.Class("gap-1 p-0 text-muted-foreground")[
                                _isOpen ? "Show less" : "Show more",
                                Lucide.ChevronDown.Class("group-data-panel-open/button:rotate-180")
                            ]
                        ]
                    ]
                ]
            ]
        ];
}
