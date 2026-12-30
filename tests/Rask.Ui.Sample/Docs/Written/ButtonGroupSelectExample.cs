namespace Parcels.Docs;

public sealed partial class ButtonGroupSelectExample : Component
{
    private static readonly (string Sign, string Name)[] Currencies = [("$", "US Dollar"), ("€", "Euro"), ("£", "British Pound")];

    private string Currency { get; set; } = "$";

    protected override Component? Render() =>
        Ui.ButtonGroup[
            Ui.ButtonGroup[
                Ui.Select.Bind(() => Currency)[
                    Ui.SelectTrigger.Class("font-mono")[Currency],
                    Ui.SelectContent.AlignItemWithTrigger(false).Align(Ui.Align.Start)[
                        Ui.SelectGroup[
                            Currencies.Select(currency => Ui.SelectItem.Key(currency.Sign).Value(currency.Sign)[currency.Sign, " ", Span.Class("text-muted-foreground")[currency.Name]])
                        ]
                    ]
                ],
                Ui.Input.Placeholder("10.00").Pattern("[0-9]*")
            ],
            Ui.ButtonGroup[Ui.Button.Outline.Icon.Aria("label", "Send")[Lucide.ArrowRight]]
        ];
}
