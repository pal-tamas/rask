using Rask.Shadcn;

namespace Parcels.Docs;

public sealed partial class ButtonGroupInputGroupExample : Component
{
    private bool _voice;

    protected override Component? Render() =>
        Ui.ButtonGroup.Class("[--radius:9999rem]")[
            Ui.ButtonGroup[Ui.Button.Outline.Icon.Aria("label", "Attach")[Lucide.Plus]],
            Ui.ButtonGroup[
                Ui.InputGroup[
                    Ui.InputGroupInput.Placeholder(_voice ? "Record and send audio..." : "Send a message...").Disabled(_voice),
                    Ui.InputGroupAddon.InlineEnd[
                        Ui.Tooltip[
                            Ui.TooltipTrigger[
                                Ui.InputGroupButton.IconXs.OnClick(() => { _voice = !_voice; }).Data(("active", _voice ? "true" : "false")).Aria(("pressed", _voice ? "true" : "false"), ("label", "Voice mode"))
                                    .Class("data-[active=true]:bg-orange-100 data-[active=true]:text-orange-700 dark:data-[active=true]:bg-orange-800 dark:data-[active=true]:text-orange-100")[Lucide.AudioLines]
                            ],
                            Ui.TooltipContent["Voice Mode"]
                        ]
                    ]
                ]
            ]
        ];
}
