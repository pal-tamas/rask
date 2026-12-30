# Field

Combine labels, controls, and help text to compose accessible form fields and grouped inputs.

<!-- example:field-demo -->

```csharp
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
```

## Usage

```csharp
Ui.FieldSet[
    Ui.FieldLegend["Profile"],
    Ui.FieldDescription["This appears on invoices and emails."],
    Ui.FieldGroup[
        Ui.Field[
            Ui.FieldLabel.For("name")["Full name"],
            Ui.Input.Id("name").Autocomplete("off").Placeholder("Evil Rabbit"),
            Ui.FieldDescription["This appears on invoices and emails."]
        ],
        Ui.Field[
            Ui.FieldLabel.For("username")["Username"],
            Ui.Input.Id("username").Autocomplete("off").Aria(("invalid", "true")),
            Ui.FieldError["Choose another username."]
        ],
        Ui.Field.Horizontal[
            Ui.Switch.Id("newsletter"),
            Ui.FieldLabel.For("newsletter")["Subscribe to the newsletter"]
        ]
    ]
]
```

Around a bound control the field does the rest: the label names it and carries the required mark, the form's refusal stands under it, and a field that is refused, disabled or not this reader's to change is drawn so. A part you write is the one that is drawn.

### Field

A single control with label, helper text, and validation.

```text
Field
├── FieldLabel
├── Input / Textarea / Switch / Select
├── FieldDescription
└── FieldError
```

### FieldGroup

Related fields in one group. Use `FieldSeparator` between sections when needed.

```text
FieldGroup
├── Field
│   ├── FieldLabel
│   ├── Input / Textarea / Switch / Select
│   ├── FieldDescription
│   └── FieldError
├── FieldSeparator
└── Field
    ├── FieldLabel
    └── Input / Textarea / Switch / Select
```

### FieldSet

Semantic grouping with a legend and description, usually containing a `FieldGroup`.

```text
FieldSet
├── FieldLegend
├── FieldDescription
└── FieldGroup
    ├── Field
    │   ├── FieldLabel
    │   ├── Input / Textarea / Switch / Select
    │   ├── FieldDescription
    │   └── FieldError
    └── Field
        ├── FieldLabel
        └── Input / Textarea / Switch / Select
```

## Anatomy

The `Field` family is designed for composing accessible forms. A typical field is structured as follows:

```csharp
Ui.Field[
    Ui.FieldLabel.For("input-id")["Label"],
    Ui.FieldDescription["Optional helper text."],
    Ui.FieldError["Validation message."]
]
```

- `Field` is the core wrapper for a single field.
- `FieldContent` is a flex column that groups label and description. Not required if you have no description.
- Wrap related fields with `FieldGroup`, and use `FieldSet` with `FieldLegend` for semantic grouping.

## Input

<!-- example:field-input -->

```csharp
Ui.FieldSet.Class("w-full max-w-xs")[
    Ui.FieldGroup[
        Ui.Field[
            Ui.FieldLabel.For("username")["Username"],
            Ui.Input.Id("username").Type(InputType.Text).Placeholder("Max Leiter"),
            Ui.FieldDescription["Choose a unique username for your account."]
        ],
        Ui.Field[
            Ui.FieldLabel.For("password")["Password"],
            Ui.FieldDescription["Must be at least 8 characters long."],
            Ui.Input.Id("password").Type(InputType.Password).Placeholder("••••••••")
        ]
    ]
]
```

## Textarea

<!-- example:field-textarea -->

```csharp
Ui.FieldSet.Class("w-full max-w-xs")[
    Ui.FieldGroup[
        Ui.Field[
            Ui.FieldLabel.For("feedback")["Feedback"],
            Ui.Textarea.Id("feedback").Placeholder("Your feedback helps us improve...").Rows(4),
            Ui.FieldDescription["Share your thoughts about our service."]
        ]
    ]
]
```

## Select

<!-- example:field-select -->

```csharp
var items = new[]
{
    new { Label = "Engineering", Value = "engineering" },
    new { Label = "Design", Value = "design" },
    new { Label = "Marketing", Value = "marketing" },
    new { Label = "Sales", Value = "sales" },
    new { Label = "Customer Support", Value = "support" },
    new { Label = "Human Resources", Value = "hr" },
    new { Label = "Finance", Value = "finance" },
    new { Label = "Operations", Value = "operations" },
};

return Ui.Field.Class("w-full max-w-xs")[
    Ui.FieldLabel["Department"],
    Ui.Select[
        Ui.SelectTrigger[Ui.SelectValue.Placeholder("Choose department")],
        Ui.SelectContent[
            Ui.SelectGroup[
                items.Select(item => Ui.SelectItem.Key(item.Value).Value(item.Value)[item.Label])
            ]
        ]
    ],
    Ui.FieldDescription["Select your department or area of work."]
];
```

## Slider

<!-- example:field-slider -->

```csharp
private int[] Price { get; set; } = [200, 800];

protected override Component? Render() =>
    Ui.Field.Class("w-full max-w-xs")[
        Ui.FieldLabel["Price Range"],
        Ui.FieldDescription[
            "Set your budget range ($", Span.Class("font-medium tabular-nums")[Price[0]], " - ", Span.Class("font-medium tabular-nums")[Price[1]], ")."
        ],
        Ui.Slider.Bind(() => Price).Live().Max(1000).Step(10).Class("mt-2 w-full")
    ];
```

## Fieldset

<!-- example:field-fieldset -->

```csharp
Ui.FieldSet.Class("w-full max-w-sm")[
    Ui.FieldLegend["Address Information"],
    Ui.FieldDescription["We need your address to deliver your order."],
    Ui.FieldGroup[
        Ui.Field[
            Ui.FieldLabel.For("street")["Street Address"],
            Ui.Input.Id("street").Type(InputType.Text).Placeholder("123 Main St")
        ],
        Div.Class("grid grid-cols-2 gap-4")[
            Ui.Field[
                Ui.FieldLabel.For("city")["City"],
                Ui.Input.Id("city").Type(InputType.Text).Placeholder("New York")
            ],
            Ui.Field[
                Ui.FieldLabel.For("zip")["Postal Code"],
                Ui.Input.Id("zip").Type(InputType.Text).Placeholder("90502")
            ]
        ]
    ]
]
```

## Checkbox

<!-- example:field-checkbox -->

```csharp
Ui.FieldGroup.Class("w-full max-w-xs")[
    Ui.FieldSet[
        Ui.FieldLegend.Label["Show these items on the desktop"],
        Ui.FieldDescription["Select the items you want to show on the desktop."],
        Ui.FieldGroup.Class("gap-3")[
            Ui.Field.Horizontal[
                Ui.Checkbox.Id("finder-pref-9k2-hard-disks-ljj"),
                Ui.FieldLabel.For("finder-pref-9k2-hard-disks-ljj").Class("font-normal")["Hard disks"]
            ],
            Ui.Field.Horizontal[
                Ui.Checkbox.Id("finder-pref-9k2-external-disks-1yg"),
                Ui.FieldLabel.For("finder-pref-9k2-external-disks-1yg").Class("font-normal")["External disks"]
            ],
            Ui.Field.Horizontal[
                Ui.Checkbox.Id("finder-pref-9k2-cds-dvds-fzt"),
                Ui.FieldLabel.For("finder-pref-9k2-cds-dvds-fzt").Class("font-normal")["CDs, DVDs, and iPods"]
            ],
            Ui.Field.Horizontal[
                Ui.Checkbox.Id("finder-pref-9k2-connected-servers-6l2"),
                Ui.FieldLabel.For("finder-pref-9k2-connected-servers-6l2").Class("font-normal")["Connected servers"]
            ]
        ]
    ],
    Ui.FieldSeparator,
    Ui.Field.Horizontal[
        Ui.Checkbox.Id("finder-pref-9k2-sync-folders-nep").Checked(),
        Ui.FieldContent[
            Ui.FieldLabel.For("finder-pref-9k2-sync-folders-nep")["Sync Desktop & Documents folders"],
            Ui.FieldDescription[
                "Your Desktop & Documents folders are being synced with iCloud Drive. You can access them from other devices."
            ]
        ]
    ]
]
```

## Radio

<!-- example:field-radio -->

```csharp
Ui.FieldSet.Class("w-full max-w-xs")[
    Ui.FieldLegend.Label["Subscription Plan"],
    Ui.FieldDescription["Yearly and lifetime plans offer significant savings."],
    Ui.RadioGroup.Value("monthly")[
        Ui.Field.Horizontal[
            Ui.RadioGroupItem.Value("monthly").Id("plan-monthly"),
            Ui.FieldLabel.For("plan-monthly").Class("font-normal")["Monthly ($9.99/month)"]
        ],
        Ui.Field.Horizontal[
            Ui.RadioGroupItem.Value("yearly").Id("plan-yearly"),
            Ui.FieldLabel.For("plan-yearly").Class("font-normal")["Yearly ($99.99/year)"]
        ],
        Ui.Field.Horizontal[
            Ui.RadioGroupItem.Value("lifetime").Id("plan-lifetime"),
            Ui.FieldLabel.For("plan-lifetime").Class("font-normal")["Lifetime ($299.99)"]
        ]
    ]
]
```

## Switch

<!-- example:field-switch -->

```csharp
Ui.Field.Horizontal.Class("w-fit")[
    Ui.FieldLabel.For("2fa")["Multi-factor authentication"],
    Ui.Switch.Id("2fa")
]
```

## Choice Card

Wrap `Field` components inside `FieldLabel` to create selectable field groups. This works with `RadioItem`, `Checkbox` and `Switch` components.

<!-- example:field-choice-card -->

```csharp
Ui.FieldGroup.Class("w-full max-w-xs")[
    Ui.FieldSet[
        Ui.FieldLegend.Label["Compute Environment"],
        Ui.FieldDescription["Select the compute environment for your cluster."],
        Ui.RadioGroup.Value("kubernetes")[
            Ui.FieldLabel.For("kubernetes-r2h")[
                Ui.Field.Horizontal[
                    Ui.FieldContent[
                        Ui.FieldTitle["Kubernetes"],
                        Ui.FieldDescription["Run GPU workloads on a K8s cluster."]
                    ],
                    Ui.RadioGroupItem.Value("kubernetes").Id("kubernetes-r2h")
                ]
            ],
            Ui.FieldLabel.For("vm-z4k")[
                Ui.Field.Horizontal[
                    Ui.FieldContent[
                        Ui.FieldTitle["Virtual Machine"],
                        Ui.FieldDescription["Access a cluster to run GPU workloads."]
                    ],
                    Ui.RadioGroupItem.Value("vm").Id("vm-z4k")
                ]
            ]
        ]
    ]
]
```

## Field Group

Stack `Field` components with `FieldGroup`. Add `FieldSeparator` to divide them.

<!-- example:field-group -->

```csharp
Ui.FieldGroup.Class("w-full max-w-xs")[
    Ui.FieldSet[
        Ui.FieldLabel["Responses"],
        Ui.FieldDescription["Get notified when ChatGPT responds to requests that take time, like research or image generation."],
        Ui.FieldGroup.Data("slot", "checkbox-group")[
            Ui.Field.Horizontal[
                Ui.Checkbox.Id("push").Checked().Disabled(),
                Ui.FieldLabel.For("push").Class("font-normal")["Push notifications"]
            ]
        ]
    ],
    Ui.FieldSeparator,
    Ui.FieldSet[
        Ui.FieldLabel["Tasks"],
        Ui.FieldDescription[
            "Get notified when tasks you've created have updates.",
            " ",
            A.Href("#")["Manage tasks"]
        ],
        Ui.FieldGroup.Data("slot", "checkbox-group")[
            Ui.Field.Horizontal[
                Ui.Checkbox.Id("push-tasks"),
                Ui.FieldLabel.For("push-tasks").Class("font-normal")["Push notifications"]
            ],
            Ui.Field.Horizontal[
                Ui.Checkbox.Id("email-tasks"),
                Ui.FieldLabel.For("email-tasks").Class("font-normal")["Email notifications"]
            ]
        ]
    ]
]
```

## Responsive Layout

- **Vertical fields:** Default orientation stacks label, control, and helper text—ideal for mobile-first layouts.
- **Horizontal fields:** Set `.Horizontal` on `Field` to align the label and control side-by-side. Pair with `FieldContent` to keep descriptions aligned.
- **Responsive fields:** Set `.Responsive` for automatic column layouts inside container-aware parents. Apply `@container/field-group` classes on `FieldGroup` to switch orientations at specific breakpoints.

<!-- example:field-responsive -->

```csharp
private readonly Profile _profile = new();

protected override Component? Render() =>
    Div.Class("w-full max-w-4xl")[
        Form.Model(_profile).OnSubmit(_ => Task.CompletedTask)[
            Ui.FieldSet[
                Ui.FieldLegend["Profile"],
                Ui.FieldDescription["Fill in your profile information."],
                Ui.FieldSeparator,
                Ui.FieldGroup[
                    Ui.Field.Responsive[
                        Ui.FieldContent[Ui.FieldLabel["Name"], Ui.FieldDescription["Provide your full name for identification"]],
                        Ui.Input.Bind(() => _profile.Name).Placeholder("Evil Rabbit")
                    ],
                    Ui.FieldSeparator,
                    Ui.Field.Responsive[
                        Ui.Button.Submit["Submit"],
                        Ui.Button.Outline["Cancel"]
                    ]
                ]
            ]
        ]
    ];

private sealed class Profile
{
    public string Name { get; set; } = "";
}
```

## Validation and Errors

- Render `FieldError` immediately after the control or inside `FieldContent` to keep error messages aligned with the field.

```csharp
Ui.Field.Data(("invalid", "true"))[
    Ui.FieldLabel.For("email")["Email"],
    Ui.Input.Id("email").Type(InputType.Email).Aria(("invalid", "true")),
    Ui.FieldError["Enter a valid email address."]
]
```

## Accessibility

- `FieldSet` and `FieldLegend` keep related controls grouped for keyboard and assistive tech users.
- `Field` outputs `role="group"` so nested controls inherit labeling from `FieldLabel` and `FieldLegend` when combined.
- Apply `FieldSeparator` sparingly to ensure screen readers encounter clear section boundaries.

### FieldSet

Container that renders a semantic `fieldset` with spacing presets.

```csharp
Ui.FieldSet[
    Ui.FieldLegend["Delivery"],
    Ui.FieldGroup
]
```

### FieldGroup

Layout wrapper that stacks `Field` components and enables container queries for responsive orientations.

```csharp
Ui.FieldGroup.Class("@container/field-group flex flex-col gap-6")[Ui.Field, Ui.Field]
```

### Field

The core wrapper for a single field. Provides orientation control, invalid state styling, and spacing.

```csharp
Ui.Field.Horizontal[
    Ui.FieldLabel.For("remember")["Remember me"],
    Ui.Switch.Id("remember")
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### FieldSet

shadcn's `FieldSet`: a `<fieldset>`.

### FieldLegend

shadcn's `FieldLegend`: a `<legend>`.

Legend element for a `FieldSet`. Switch to the `label` variant to align with label sizing.

```csharp
Ui.FieldLegend.Label["Notification Preferences"]
```

The `FieldLegend` has two variants: `legend` and `label`. The `label` variant applies label sizing and alignment. Handy if you have nested `FieldSet`.

| Step | Takes | |
|---|---|---|
| `.Variant` | `.Label` | shadcn's `variant`; `legend` when unset. |

### FieldGroup

shadcn's `FieldGroup`: a `<div>`.

### Field

shadcn's `Field`: a control with its label, its help and its error.

| Step | Takes | |
|---|---|---|
| `.Orientation` | `.Horizontal` `.Responsive` | Label over the control when unset; `.Horizontal` beside it. |
| `.Bind` | `Expression<Func<T>>` | The member. |

### FieldContent

shadcn's `FieldContent`: a `<div>`.

Flex column that groups control and descriptions when the label sits beside the control. Not required if you have no description.

```csharp
Ui.Field[
    Ui.Checkbox.Id("notifications"),
    Ui.FieldContent[
        Ui.FieldLabel.For("notifications")["Notifications"],
        Ui.FieldDescription["Email, SMS, and push options."]
    ]
]
```

### FieldLabel

shadcn's `FieldLabel`: a `<label>`.

Label styled for both direct inputs and nested `Field` children.

```csharp
Ui.FieldLabel.For("email")["Email"]
```

| Step | Takes | |
|---|---|---|
| `.For` | `string` | The id of the control it names. In a field around a bound control, that one. |

### FieldTitle

shadcn's `FieldTitle`: a `<div>`.

Renders a title with label styling inside `FieldContent`.

```csharp
Ui.FieldContent[
    Ui.FieldTitle["Enable Touch ID"],
    Ui.FieldDescription["Unlock your device faster."]
]
```

### FieldDescription

shadcn's `FieldDescription`: a `<p>`.

Helper text slot that automatically balances long lines in horizontal layouts.

```csharp
Ui.FieldDescription["We never share your email with anyone."]
```

### FieldSeparator

shadcn's `FieldSeparator`: a line between groups, with a word on it or none.

Visual divider to separate sections inside a `FieldGroup`. Accepts optional inline content.

```csharp
Ui.FieldSeparator["Or continue with"]
```

### FieldError

shadcn's `FieldError`: your words, or, in a field around a bound control, what the form refuses it for. Nothing while there is nothing to say.

`FieldError` also accepts issues produced by any validator that implements [Standard Schema](https://standardschema.dev/), including Zod, Valibot, and ArkType. Pass the `issues` array from the schema result directly to render a unified error list across libraries.
