namespace Rask.Site.Kit;

/// <summary>The kit's pages with their menu: beside them on a wide screen, in a sheet behind a button on a phone.</summary>
public sealed partial class KitFrame : Component
{
    /// <summary>The address of a page of the kit by its name.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    protected override Component? Render() =>
        Div.Class("mx-auto flex w-full max-w-[90rem] gap-10 px-4 py-6 md:px-8")[
            Aside.Class("sticky top-20 h-[calc(100dvh-6rem)] w-56 shrink-0 self-start overflow-y-auto max-lg:hidden").Aria("label", "Components")[KitMenu.Address(Address).Words(true)],
            Div.Class("min-w-0 flex-1")[
                Div.Class("mb-6 lg:hidden")[
                    Ui.Sheet[
                        Ui.SheetTrigger[Ui.Button.Outline.Sm[Lucide.PanelLeft, "Components"]],
                        Ui.SheetContent.Left[
                            Ui.SheetHeader[Ui.SheetTitle["Components"]],
                            Div.Class("min-h-0 flex-1 overflow-y-auto px-4 pb-6")[KitMenu.Address(Address)]
                        ]
                    ]
                ],
                Children ?? []
            ],
            Ui.Toaster
        ];
}
