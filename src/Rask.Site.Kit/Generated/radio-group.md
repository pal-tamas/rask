# Radio Group

A set of checkable buttons—known as radio buttons—where no more than one of the buttons can be checked at a time.

<!-- example:radio-group-demo -->

```csharp
Ui.RadioGroup.Value("comfortable").Class("w-fit")[
    Div.Class("flex items-center gap-3")[
        Ui.RadioGroupItem.Value("default").Id("r1"),
        Ui.Label.For("r1")["Default"]
    ],
    Div.Class("flex items-center gap-3")[
        Ui.RadioGroupItem.Value("comfortable").Id("r2"),
        Ui.Label.For("r2")["Comfortable"]
    ],
    Div.Class("flex items-center gap-3")[
        Ui.RadioGroupItem.Value("compact").Id("r3"),
        Ui.Label.For("r3")["Compact"]
    ]
]
```

## Usage

```csharp
Ui.RadioGroup.Value("option-one")[
    Div.Class("flex items-center gap-3")[
        Ui.RadioGroupItem.Value("option-one").Id("option-one"),
        Ui.Label.For("option-one")["Option One"]
    ],
    Div.Class("flex items-center gap-3")[
        Ui.RadioGroupItem.Value("option-two").Id("option-two"),
        Ui.Label.For("option-two")["Option Two"]
    ]
]
```

The browser's own radio, so the arrows, the label and the form are the platform's.

## Composition

Use the following composition to build a `RadioGroup`:

```text
RadioGroup
├── RadioGroupItem
└── RadioGroupItem
```

## Description

Radio group items with a description using the `Field` component.

<!-- example:radio-group-description -->

```csharp
Ui.RadioGroup.Value("comfortable").Class("w-fit")[
    Ui.Field.Horizontal[
        Ui.RadioGroupItem.Value("default").Id("desc-r1"),
        Ui.FieldContent[
            Ui.FieldLabel.For("desc-r1")["Default"],
            Ui.FieldDescription["Standard spacing for most use cases."]
        ]
    ],
    Ui.Field.Horizontal[
        Ui.RadioGroupItem.Value("comfortable").Id("desc-r2"),
        Ui.FieldContent[
            Ui.FieldLabel.For("desc-r2")["Comfortable"],
            Ui.FieldDescription["More space between elements."]
        ]
    ],
    Ui.Field.Horizontal[
        Ui.RadioGroupItem.Value("compact").Id("desc-r3"),
        Ui.FieldContent[
            Ui.FieldLabel.For("desc-r3")["Compact"],
            Ui.FieldDescription["Minimal spacing for dense layouts."]
        ]
    ]
]
```

## Choice Card

Use `FieldLabel` to wrap the entire `Field` for a clickable card-style selection.

<!-- example:radio-group-choice-card -->

```csharp
Ui.RadioGroup.Value("plus").Class("max-w-sm")[
    Ui.FieldLabel.For("plus-plan")[
        Ui.Field.Horizontal[
            Ui.FieldContent[
                Ui.FieldTitle["Plus"],
                Ui.FieldDescription["For individuals and small teams."]
            ],
            Ui.RadioGroupItem.Value("plus").Id("plus-plan")
        ]
    ],
    Ui.FieldLabel.For("pro-plan")[
        Ui.Field.Horizontal[
            Ui.FieldContent[
                Ui.FieldTitle["Pro"],
                Ui.FieldDescription["For growing businesses."]
            ],
            Ui.RadioGroupItem.Value("pro").Id("pro-plan")
        ]
    ],
    Ui.FieldLabel.For("enterprise-plan")[
        Ui.Field.Horizontal[
            Ui.FieldContent[
                Ui.FieldTitle["Enterprise"],
                Ui.FieldDescription["For large teams and enterprises."]
            ],
            Ui.RadioGroupItem.Value("enterprise").Id("enterprise-plan")
        ]
    ]
]
```

## Fieldset

Use `FieldSet` and `FieldLegend` to group radio items with a label and description.

<!-- example:radio-group-fieldset -->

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

## Disabled

Use `.Disabled` on `RadioGroup` to disable all items.

<!-- example:radio-group-disabled -->

```csharp
Ui.RadioGroup.Value("option2").Class("w-fit")[
    Ui.Field.Horizontal.Data(("disabled", "true"))[
        Ui.RadioGroupItem.Value("option1").Id("disabled-1").Disabled(),
        Ui.FieldLabel.For("disabled-1").Class("font-normal")["Disabled"]
    ],
    Ui.Field.Horizontal[
        Ui.RadioGroupItem.Value("option2").Id("disabled-2"),
        Ui.FieldLabel.For("disabled-2").Class("font-normal")["Option 2"]
    ],
    Ui.Field.Horizontal[
        Ui.RadioGroupItem.Value("option3").Id("disabled-3"),
        Ui.FieldLabel.For("disabled-3").Class("font-normal")["Option 3"]
    ]
]
```

## Invalid

<!-- example:radio-group-invalid -->

```csharp
Ui.FieldSet.Class("w-full max-w-xs")[
    Ui.FieldLegend.Label["Notification Preferences"],
    Ui.FieldDescription["Choose how you want to receive notifications."],
    Ui.RadioGroup.Value("email")[
        Ui.Field.Horizontal.Data(("invalid", "true"))[
            Ui.RadioGroupItem.Value("email").Id("invalid-email").Aria(("invalid", "true")),
            Ui.FieldLabel.For("invalid-email").Class("font-normal")["Email only"]
        ],
        Ui.Field.Horizontal.Data(("invalid", "true"))[
            Ui.RadioGroupItem.Value("sms").Id("invalid-sms").Aria(("invalid", "true")),
            Ui.FieldLabel.For("invalid-sms").Class("font-normal")["SMS only"]
        ],
        Ui.Field.Horizontal.Data(("invalid", "true"))[
            Ui.RadioGroupItem.Value("both").Id("invalid-both").Aria(("invalid", "true")),
            Ui.FieldLabel.For("invalid-both").Class("font-normal")["Both Email & SMS"]
        ]
    ]
]
```

In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. `Ui.Field.Data(("invalid", "true"))` and `.Aria(("invalid", "true"))` say it by hand.

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### RadioGroup

shadcn's `RadioGroup`: one of a few, all in sight. Inside `Ui.Field.Bind(…)` it takes the field's member.

| Step | Takes | |
|---|---|---|
| `.Disabled` | `bool` | Whether it takes no input. |
| `.Name` | `string` | What it is posted under, in a form of the browser's own. |
| `.Bind` | `Expression<Func<T>>` | The member it reads and writes. |
| `.Validate` | `Validator<T>` | A rule for the member, run when its value arrives. |
| `.AfterBind` | `Callback<T>` | Runs after the member was written. |
| `.Value` | `T` | What it holds, where the page keeps it. |
| `.OnChange` | `Callback<T>` | Runs with the new value, where the page keeps it. |

### RadioGroupItem

shadcn's `RadioGroupItem`: one of the group. Its words are a label's, by its `Id`.

| Step | Takes | |
|---|---|---|
| `.Value` | `object` | What is chosen with it. |
| `.Disabled` | `bool` | Whether it can't be chosen. |
