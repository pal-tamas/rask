namespace Parcels.Docs;

public sealed partial class HoverCardSidesExample : Component
{
    protected override Component? Render() =>
        Div.Class("flex flex-wrap justify-center gap-2")[
            new[] { Ui.Side.Left, Ui.Side.Top, Ui.Side.Bottom, Ui.Side.Right }.Select(side =>
                Ui.HoverCard.Key(side)[
                    Ui.HoverCardTrigger.Delay(100).CloseDelay(100)[Ui.Button.Outline[side.ToString()]],
                    Ui.HoverCardContent.Side(side)[
                        Div.Class("flex flex-col gap-1")[
                            H4.Class("font-medium")["Hover Card"],
                            P[$"This hover card appears on the {side.ToString().ToLowerInvariant()} side of the trigger."]
                        ]
                    ]
                ])
        ];
}
