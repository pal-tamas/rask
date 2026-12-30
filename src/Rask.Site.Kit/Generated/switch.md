# Switch

A control that allows the user to toggle between checked and not checked.

<!-- example:switch-demo -->

```csharp
Div.Class("flex items-center space-x-2")[
    Ui.Switch.Id("airplane-mode"),
    Ui.Label.For("airplane-mode")["Airplane Mode"]
]
```

## Usage

```csharp
Ui.Switch
```

## Description

<!-- example:switch-description -->

```csharp
Ui.Field.Horizontal.Class("max-w-sm")[
    Ui.FieldContent[
        Ui.FieldLabel.For("switch-focus-mode")["Share across devices"],
        Ui.FieldDescription["Focus is shared across devices, and turns off when you leave the app."]
    ],
    Ui.Switch.Id("switch-focus-mode")
]
```

## Choice Card

Card-style selection where `FieldLabel` wraps the entire `Field` for a clickable card pattern.

<!-- example:switch-choice-card -->

```csharp
Ui.FieldGroup.Class("w-full max-w-sm")[
    Ui.FieldLabel.For("switch-share")[
        Ui.Field.Horizontal[
            Ui.FieldContent[
                Ui.FieldTitle["Share across devices"],
                Ui.FieldDescription["Focus is shared across devices, and turns off when you leave the app."]
            ],
            Ui.Switch.Id("switch-share")
        ]
    ],
    Ui.FieldLabel.For("switch-notifications")[
        Ui.Field.Horizontal[
            Ui.FieldContent[
                Ui.FieldTitle["Enable notifications"],
                Ui.FieldDescription["Receive notifications when focus mode is enabled or disabled."]
            ],
            Ui.Switch.Id("switch-notifications").Checked()
        ]
    ]
]
```

## Disabled

Add `.Disabled` to the `Switch` component to disable the switch.

<!-- example:switch-disabled -->

```csharp
Ui.Field.Horizontal.Class("w-fit").Data(("disabled", "true"))[
    Ui.Switch.Id("switch-disabled-unchecked").Disabled(),
    Ui.FieldLabel.For("switch-disabled-unchecked")["Disabled"]
]
```

`.Disabled()` on the control is enough: the field around it is drawn so too, as it is for a member this reader may not change.

## Invalid

<!-- example:switch-invalid -->

```csharp
Ui.Field.Horizontal.Class("max-w-sm").Data(("invalid", "true"))[
    Ui.FieldContent[
        Ui.FieldLabel.For("switch-terms")["Accept terms and conditions"],
        Ui.FieldDescription["You must accept the terms and conditions to continue."]
    ],
    Ui.Switch.Id("switch-terms").Aria(("invalid", "true"))
]
```

In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. `Ui.Field.Data(("invalid", "true"))` and `.Aria(("invalid", "true"))` say it by hand.

## Size

Use `.Size` to change the size of the switch.

<!-- example:switch-sizes -->

```csharp
Ui.FieldGroup.Class("w-full max-w-[10rem]")[
    Ui.Field.Horizontal[
        Ui.Switch.Sm.Id("switch-size-sm"),
        Ui.FieldLabel.For("switch-size-sm")["Small"]
    ],
    Ui.Field.Horizontal[
        Ui.Switch.Id("switch-size-default"),
        Ui.FieldLabel.For("switch-size-default")["Default"]
    ]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Switch

shadcn's `Switch`: plain, or, inside `Ui.Field.Bind(…)`, over the field's member.

| Step | Takes | |
|---|---|---|
| `.Checked` | `bool` | On at first. |
| `.Size` | `.Sm` | How large it is. `default` when unset. |
| `.Disabled` | `bool` | Whether it takes no input. |
| `.Name` | `string` | What it is posted under, in a form of the browser's own. |
| `.Bind` | `Expression<Func<T>>` | The member it reads and writes. |
| `.Validate` | `Validator<T>` | A rule for the member, run when its value arrives. |
| `.AfterBind` | `Callback<T>` | Runs after the member was written. |
| `.Value` | `T` | What it holds, where the page keeps it. |
| `.OnChange` | `Callback<T>` | Runs with the new value, where the page keeps it. |
