using System.ComponentModel.DataAnnotations;

namespace Parcels.Docs;

public sealed partial class FieldDemoExample : Component
{
    private static readonly string[] Months = [.. Enumerable.Range(1, 12).Select(static month => month.ToString("00"))];

    private static readonly string[] Years = ["2024", "2025", "2026", "2027", "2028", "2029"];

    private Payment Order { get; } = new();

    protected override Component? Render() =>
        Div.Class("w-full max-w-md")[
            Form.Model(Order).OnSubmit(_ => { })[
                Ui.FieldGroup[
                    Ui.FieldSet[
                        Ui.FieldLegend["Payment Method"],
                        Ui.FieldDescription["All transactions are secure and encrypted"],
                        Ui.FieldGroup[
                            Ui.Field[Ui.FieldLabel["Name on Card"], Ui.Input.Bind(() => Order.Name).Placeholder("Evil Rabbit")],
                            Ui.Field[
                                Ui.FieldLabel["Card Number"],
                                Ui.Input.Bind(() => Order.Card).Placeholder("1234 5678 9012 3456"),
                                Ui.FieldDescription["Enter your 16-digit card number"]
                            ],
                            Div.Class("grid grid-cols-3 gap-4")[
                                Ui.Field[Ui.FieldLabel["Month"], Ui.Select.Bind(() => Order.Month).Items(Months).Placeholder("MM")],
                                Ui.Field[Ui.FieldLabel["Year"], Ui.Select.Bind(() => Order.Year).Items(Years).Placeholder("YYYY")],
                                Ui.Field[Ui.FieldLabel["CVV"], Ui.Input.Bind(() => Order.Cvv).Placeholder("123")]
                            ]
                        ]
                    ],
                    Ui.FieldSeparator,
                    Ui.FieldSet[
                        Ui.FieldLegend["Billing Address"],
                        Ui.FieldDescription["The billing address associated with your payment method"],
                        Ui.FieldGroup[
                            Ui.Field.Horizontal[Ui.Checkbox.Bind(() => Order.SameAddress), Ui.FieldLabel.Class("font-normal")["Same as shipping address"]]
                        ]
                    ],
                    Ui.FieldSet[
                        Ui.FieldGroup[
                            Ui.Field[
                                Ui.FieldLabel["Comments"],
                                Ui.Textarea.Bind(() => Order.Comments).Placeholder("Add any additional comments").Class("resize-none")
                            ]
                        ]
                    ],
                    Ui.Field.Horizontal[Ui.Button.Submit["Submit"], Ui.Button.Outline["Cancel"]]
                ]
            ]
        ];

    private sealed class Payment
    {
        [Required]
        public string Name { get; set; } = "";

        [Required]
        public string Card { get; set; } = "";

        public string? Month { get; set; }

        public string? Year { get; set; }

        [Required]
        public string Cvv { get; set; } = "";

        public bool SameAddress { get; set; } = true;

        public string? Comments { get; set; }
    }
}
