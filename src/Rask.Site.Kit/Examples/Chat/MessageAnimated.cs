namespace Rask.Site.Kit;

/// <summary>A message in a list of messages, as shadcn's examples draw it: a bubble with a paragraph for each part of the text. The reader's own comes up into its place.</summary>
internal sealed partial class MessageAnimated : Component
{
    public required ChatLine Message { get; set; }

    public bool? ScrollAnchor { get; set; }

    protected override Component? Render() =>
        Ui.MessageScrollerItem.MessageId(Message.Id).ScrollAnchor(ScrollAnchor ?? Message.IsUser).Class(Message.IsUser ? "animate-in fade-in slide-in-from-bottom-2 duration-300 motion-reduce:animate-none" : null)[
            Ui.Message.Align(Message.IsUser ? Ui.MessageAlign.End : null)[
                Ui.MessageContent[
                    Ui.Bubble.Variant(Message.IsUser ? Ui.BubbleVariant.Muted : Ui.BubbleVariant.Ghost)[
                        Ui.BubbleContent.Class("space-y-2")[
                            Message.Text.Split("\n\n").Select(static (paragraph, i) => P.Key(i).Class("whitespace-pre-wrap")[paragraph])
                        ]
                    ]
                ]
            ]
        ];
}
