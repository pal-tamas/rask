# Label

Renders an accessible label associated with controls.

<!-- example:label-demo -->

```csharp
Div.Class("flex gap-2")[
    Ui.Checkbox.Id("terms"),
    Ui.Label.For("terms")["Accept terms and conditions"]
]
```

For form fields, use the [Field](field.md) component which includes built-in label, description, and error handling.

## Usage

```csharp
Ui.Label.For("email")["Your email address"]
```

## Label in Field

For form fields, use the [Field](field.md) component which
includes built-in `FieldLabel`, `FieldDescription`, and `FieldError` components.

```csharp
Ui.Field[
    Ui.FieldLabel.For("email")["Your email address"],
    Ui.Input.Id("email")
]
```

<!-- example:field-demo min-h-[44rem] -->

```csharp
private readonly Answers _answers = new();

protected override Component? Render()
{
    var months = new[]
    {
        new { Label = "01", Value = "01" },
        new { Label = "02", Value = "02" },
        new { Label = "03", Value = "03" },
        new { Label = "04", Value = "04" },
        new { Label = "05", Value = "05" },
        new { Label = "06", Value = "06" },
        new { Label = "07", Value = "07" },
        new { Label = "08", Value = "08" },
        new { Label = "09", Value = "09" },
        new { Label = "10", Value = "10" },
        new { Label = "11", Value = "11" },
        new { Label = "12", Value = "12" },
    };
    var years = new[]
    {
        new { Label = "2024", Value = "2024" },
        new { Label = "2025", Value = "2025" },
        new { Label = "2026", Value = "2026" },
        new { Label = "2027", Value = "2027" },
        new { Label = "2028", Value = "2028" },
        new { Label = "2029", Value = "2029" },
    };

    return Div.Class("w-full max-w-md")[
        Form.Model(_answers).OnSubmit(_ => { })[
            Ui.FieldGroup[
                Ui.FieldSet[
                    Ui.FieldLegend["Payment Method"],
                    Ui.FieldDescription["All transactions are secure and encrypted"],
                    Ui.FieldGroup[
                        Ui.Field[
                            Ui.FieldLabel.For("checkout-7j9-card-name-43j")["Name on Card"],
                            Ui.Input.Bind(() => _answers.NameOnCard).Id("checkout-7j9-card-name-43j").Placeholder("Evil Rabbit")
                        ],
                        Ui.Field[
                            Ui.FieldLabel.For("checkout-7j9-card-number-uw1")["Card Number"],
                            Ui.Input.Bind(() => _answers.CardNumber).Id("checkout-7j9-card-number-uw1").Placeholder("1234 5678 9012 3456"),
                            Ui.FieldDescription["Enter your 16-digit card number"]
                        ],
                        Div.Class("grid grid-cols-3 gap-4")[
                            Ui.Field[
                                Ui.FieldLabel.For("checkout-exp-month-ts6")["Month"],
                                Ui.Select[
                                    Ui.SelectTrigger.Id("checkout-exp-month-ts6")[Ui.SelectValue.Placeholder("MM")],
                                    Ui.SelectContent[
                                        Ui.SelectGroup[
                                            months.Select(item => Ui.SelectItem.Key(item.Value).Value(item.Value)[item.Label])
                                        ]
                                    ]
                                ]
                            ],
                            Ui.Field[
                                Ui.FieldLabel.For("checkout-7j9-exp-year-f59")["Year"],
                                Ui.Select[
                                    Ui.SelectTrigger.Id("checkout-7j9-exp-year-f59")[Ui.SelectValue.Placeholder("YYYY")],
                                    Ui.SelectContent[
                                        Ui.SelectGroup[
                                            years.Select(item => Ui.SelectItem.Key(item.Value).Value(item.Value)[item.Label])
                                        ]
                                    ]
                                ]
                            ],
                            Ui.Field[
                                Ui.FieldLabel.For("checkout-7j9-cvv")["CVV"],
                                Ui.Input.Bind(() => _answers.CVV).Id("checkout-7j9-cvv").Placeholder("123")
                            ]
                        ]
                    ]
                ],
                Ui.FieldSeparator,
                Ui.FieldSet[
                    Ui.FieldLegend["Billing Address"],
                    Ui.FieldDescription["The billing address associated with your payment method"],
                    Ui.FieldGroup[
                        Ui.Field.Horizontal[
                            Ui.Checkbox.Bind(() => _answers.SameAsShippingAddress).Id("checkout-7j9-same-as-shipping-wgm"),
                            Ui.FieldLabel.For("checkout-7j9-same-as-shipping-wgm").Class("font-normal")["Same as shipping address"]
                        ]
                    ]
                ],
                Ui.FieldSet[
                    Ui.FieldGroup[
                        Ui.Field[
                            Ui.FieldLabel.For("checkout-7j9-optional-comments")["Comments"],
                            Ui.Textarea.Bind(() => _answers.Comments).Id("checkout-7j9-optional-comments").Placeholder("Add any additional comments").Class("resize-none")
                        ]
                    ]
                ],
                Ui.Field.Horizontal[
                    Ui.Button.Submit["Submit"],
                    Ui.Button.Outline["Cancel"]
                ]
            ]
        ]
    ];
}

private sealed class Answers
{
    public string NameOnCard { get; set; } = "";

    public string CardNumber { get; set; } = "";

    public string CVV { get; set; } = "";

    public bool SameAsShippingAddress { get; set; } = true;

    public string? Comments { get; set; }
}
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Label

shadcn's `Label`: a `<label>`.

| Step | Takes | |
|---|---|---|
| `.For` | `string` | The id of the control it names. |
