using Rask.Shadcn;

namespace Parcels.Docs;

public sealed partial class SheetSideExample : Component
{
    protected override Component? Render() =>
        Div.Class("flex flex-wrap gap-2")[
            Side("Top", Ui.SheetContent.Top), Side("Right", Ui.SheetContent), Side("Bottom", Ui.SheetContent.Bottom), Side("Left", Ui.SheetContent.Left)
        ];

    private static Component Side(string name, UiSheetContent content) =>
        Ui.Sheet.Key(name)[
            Ui.SheetTrigger[Ui.Button.Outline[name]],
            content.Class("data-[side=bottom]:max-h-[50vh] data-[side=top]:max-h-[50vh]")[
                Ui.SheetHeader[
                    Ui.SheetTitle["Edit profile"],
                    Ui.SheetDescription["Make changes to your profile here. Click save when you're done."]
                ],
                Div.Class("no-scrollbar overflow-y-auto px-4")[
                    Enumerable.Range(0, 10).Select(i => P.Key(i).Class("mb-2 leading-relaxed")["Lorem ipsum dolor sit amet, consectetur adipiscing elit."])
                ],
                Ui.SheetFooter[Ui.Button["Save changes"], Ui.SheetClose[Ui.Button.Outline["Cancel"]]]
            ]
        ];
}
