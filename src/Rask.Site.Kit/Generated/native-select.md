# Native Select

A styled native HTML select element with consistent design system integration.

import { InfoIcon } from "lucide-react"

}> For a styled select component, see the [Select](select.md) component.

<!-- example:native-select-demo -->

```csharp
Ui.NativeSelect[
    Ui.NativeSelectOption.Value("")["Select status"],
    Ui.NativeSelectOption.Value("todo")["Todo"],
    Ui.NativeSelectOption.Value("in-progress")["In Progress"],
    Ui.NativeSelectOption.Value("done")["Done"],
    Ui.NativeSelectOption.Value("cancelled")["Cancelled"]
]
```

## Usage

```csharp
Ui.NativeSelect[
    Ui.NativeSelectOption.Value("")["Select a fruit"],
    Ui.NativeSelectOption.Value("apple")["Apple"],
    Ui.NativeSelectOption.Value("banana")["Banana"],
    Ui.NativeSelectOption.Value("blueberry")["Blueberry"],
    Ui.NativeSelectOption.Value("pineapple")["Pineapple"]
]
```

### Simple

Options placed directly under `NativeSelect` (no `NativeSelectOptGroup`).

```text
NativeSelect
├── NativeSelectOption
├── NativeSelectOption
├── NativeSelectOption
└── NativeSelectOption
```

### With groups

Use `NativeSelectOptGroup` to organize options into categories.

```text
NativeSelect
├── NativeSelectOptGroup
│   ├── NativeSelectOption
│   └── NativeSelectOption
└── NativeSelectOptGroup
    ├── NativeSelectOption
    └── NativeSelectOption
```

## Groups

Use `NativeSelectOptGroup` to organize options into categories.

<!-- example:native-select-groups -->

```csharp
Ui.NativeSelect[
    Ui.NativeSelectOption.Value("")["Select department"],
    Ui.NativeSelectOptGroup.Label("Engineering")[
        Ui.NativeSelectOption.Value("frontend")["Frontend"],
        Ui.NativeSelectOption.Value("backend")["Backend"],
        Ui.NativeSelectOption.Value("devops")["DevOps"]
    ],
    Ui.NativeSelectOptGroup.Label("Sales")[
        Ui.NativeSelectOption.Value("sales-rep")["Sales Rep"],
        Ui.NativeSelectOption.Value("account-manager")["Account Manager"],
        Ui.NativeSelectOption.Value("sales-director")["Sales Director"]
    ],
    Ui.NativeSelectOptGroup.Label("Operations")[
        Ui.NativeSelectOption.Value("support")["Customer Support"],
        Ui.NativeSelectOption.Value("product-manager")["Product Manager"],
        Ui.NativeSelectOption.Value("ops-manager")["Operations Manager"]
    ]
]
```

## Disabled

Add `.Disabled` to the `NativeSelect` component to disable the select.

<!-- example:native-select-disabled -->

```csharp
Ui.NativeSelect.Disabled()[
    Ui.NativeSelectOption.Value("")["Disabled"],
    Ui.NativeSelectOption.Value("apple")["Apple"],
    Ui.NativeSelectOption.Value("banana")["Banana"],
    Ui.NativeSelectOption.Value("blueberry")["Blueberry"]
]
```

## Invalid

<!-- example:native-select-invalid -->

```csharp
Ui.NativeSelect.Aria(("invalid", "true"))[
    Ui.NativeSelectOption.Value("")["Error state"],
    Ui.NativeSelectOption.Value("apple")["Apple"],
    Ui.NativeSelectOption.Value("banana")["Banana"],
    Ui.NativeSelectOption.Value("blueberry")["Blueberry"]
]
```

In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. `Ui.Field.Data(("invalid", "true"))` and `.Aria(("invalid", "true"))` say it by hand.

## Native Select vs Select

- Use `NativeSelect` for native browser behavior, better performance, or mobile-optimized dropdowns.
- Use `Select` for custom styling, animations, or complex interactions.

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### NativeSelect

shadcn's `NativeSelect`: the browser's own list. Inside `Ui.Field.Bind(…)` it takes the field's member.

The main select component that wraps the native HTML select element.

```csharp
Ui.NativeSelect[
    Ui.NativeSelectOption.Value("option1")["Option 1"],
    Ui.NativeSelectOption.Value("option2")["Option 2"]
]
```

| Step | Takes | |
|---|---|---|
| `.Size` | `.Sm` | How large it is. `default` when unset. |
| `.Disabled` | `bool` | Whether it takes no input. |
| `.Name` | `string` | What it is posted under, in a form of the browser's own. |
| `.Bind` | `Expression<Func<T>>` | The member it reads and writes. |
| `.Validate` | `Validator<T>` | A rule for the member, run when its value arrives. |
| `.AfterBind` | `Callback<T>` | Runs after the member was written. |
| `.Value` | `T` | What it holds, where the page keeps it. |
| `.OnChange` | `Callback<T>` | Runs with the new value, where the page keeps it. |

### NativeSelectOption

shadcn's `NativeSelectOption`.

Represents an individual option within the select.

| Step | Takes | |
|---|---|---|
| `.Value` | `string` | What is chosen with it. |
| `.Disabled` | `bool` | Whether it can't be chosen. |

### NativeSelectOptGroup

shadcn's `NativeSelectOptGroup`: options under one heading.

Groups related options together for better organization.

```csharp
Ui.NativeSelectOptGroup.Label("Fruits")[
    Ui.NativeSelectOption.Value("apple")["Apple"],
    Ui.NativeSelectOption.Value("banana")["Banana"]
]
```

| Step | Takes | |
|---|---|---|
| `.Label` | `string` | The heading. |
| `.Disabled` | `bool` | Whether none of them can be chosen. |
