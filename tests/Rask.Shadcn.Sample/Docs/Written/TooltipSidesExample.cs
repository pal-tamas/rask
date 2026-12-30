using Rask.Shadcn;

namespace Parcels.Docs;

public sealed partial class TooltipSidesExample : Component
{
    protected override Component? Render() =>
        Div.Class("flex flex-wrap gap-2")[
            new[] { Ui.Side.Left, Ui.Side.Top, Ui.Side.Bottom, Ui.Side.Right }.Select(side =>
                Ui.Tooltip.Key(side)[
                    Ui.TooltipTrigger[Ui.Button.Outline.Class("w-fit")[side.ToString()]],
                    Ui.TooltipContent.Side(side)[P["Add to library"]]
                ])
        ];
}
