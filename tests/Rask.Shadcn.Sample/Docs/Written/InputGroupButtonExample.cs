using Rask.Shadcn;

namespace Parcels.Docs;

public sealed partial class InputGroupButtonExample : Component
{
    private bool _favorite;

    protected override Component? Render() =>
        Div.Class("grid w-full max-w-sm gap-6")[
            Ui.InputGroup[
                Ui.InputGroupInput.Placeholder("https://x.com/shadcn").ReadOnly().Aria(("label", "Address")),
                Ui.InputGroupAddon.InlineEnd[Ui.InputGroupButton.IconXs.Aria(("label", "Copy"))[Lucide.Copy]]
            ],
            Ui.InputGroup.Class("[--radius:9999px]")[
                Ui.InputGroupAddon[
                    Ui.Popover[
                        Ui.PopoverTrigger[Ui.InputGroupButton.Secondary.IconXs.Aria(("label", "About this connection"))[Lucide.Info]],
                        Ui.PopoverContent.Align(Ui.Align.Start).Class("flex flex-col gap-1 rounded-xl text-sm")[
                            P.Class("font-medium")["Your connection is not secure."],
                            P["You should not enter any sensitive information on this site."]
                        ]
                    ]
                ],
                Ui.InputGroupAddon.Class("pl-1.5 text-muted-foreground")["https://"],
                Ui.InputGroupInput.Id("input-secure-19").Aria(("label", "Site")),
                Ui.InputGroupAddon.InlineEnd[
                    Ui.InputGroupButton.IconXs.OnClick(() => { _favorite = !_favorite; }).Aria(("label", "Favourite"), ("pressed", _favorite ? "true" : "false"))[
                        Lucide.Star.Class(_favorite ? "fill-blue-600 stroke-blue-600" : "")
                    ]
                ]
            ],
            Ui.InputGroup[
                Ui.InputGroupInput.Placeholder("Type to search...").Aria(("label", "Search")),
                Ui.InputGroupAddon.InlineEnd[Ui.InputGroupButton.Secondary["Search"]]
            ]
        ];
}
