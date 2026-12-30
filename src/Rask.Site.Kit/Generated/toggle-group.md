# Toggle Group

A set of two-state buttons that can be toggled on or off.

<!-- example:toggle-group-demo -->

```csharp
Ui.ToggleGroup.Outline.Multiple()[
    Ui.ToggleGroupItem.Value("bold").Aria(("label", "Toggle bold"))[Lucide.Bold],
    Ui.ToggleGroupItem.Value("italic").Aria(("label", "Toggle italic"))[Lucide.Italic],
    Ui.ToggleGroupItem.Value("strikethrough").Aria(("label", "Toggle strikethrough"))[Lucide.Underline]
]
```

## Usage

```csharp
Ui.ToggleGroup[
    Ui.ToggleGroupItem.Value("a")["A"],
    Ui.ToggleGroupItem.Value("b")["B"],
    Ui.ToggleGroupItem.Value("c")["C"]
]
```

## Composition

Use the following composition to build a `ToggleGroup`:

```text
ToggleGroup
├── ToggleGroupItem
└── ToggleGroupItem
```

## Outline

Use `.Outline` for an outline style.

<!-- example:toggle-group-outline -->

```csharp
Ui.ToggleGroup.Outline.Value("all")[
    Ui.ToggleGroupItem.Value("all").Aria(("label", "Toggle all"))["All"],
    Ui.ToggleGroupItem.Value("missed").Aria(("label", "Toggle missed"))["Missed"]
]
```

## Size

Use `.Size` to change the size of the toggle group.

<!-- example:toggle-group-sizes -->

```csharp
Div.Class("flex flex-col gap-4")[
    Ui.ToggleGroup.Sm.Outline.Value("top")[
        Ui.ToggleGroupItem.Value("top").Aria(("label", "Toggle top"))["Top"],
        Ui.ToggleGroupItem.Value("bottom").Aria(("label", "Toggle bottom"))["Bottom"],
        Ui.ToggleGroupItem.Value("left").Aria(("label", "Toggle left"))["Left"],
        Ui.ToggleGroupItem.Value("right").Aria(("label", "Toggle right"))["Right"]
    ],
    Ui.ToggleGroup.Outline.Value("top")[
        Ui.ToggleGroupItem.Value("top").Aria(("label", "Toggle top"))["Top"],
        Ui.ToggleGroupItem.Value("bottom").Aria(("label", "Toggle bottom"))["Bottom"],
        Ui.ToggleGroupItem.Value("left").Aria(("label", "Toggle left"))["Left"],
        Ui.ToggleGroupItem.Value("right").Aria(("label", "Toggle right"))["Right"]
    ]
]
```

## Spacing

Use `spacing` to add spacing between toggle group items.

<!-- example:toggle-group-spacing -->

```csharp
Ui.ToggleGroup.Sm.Outline.Value("top").Spacing(2)[
    Ui.ToggleGroupItem.Value("top").Aria(("label", "Toggle top"))["Top"],
    Ui.ToggleGroupItem.Value("bottom").Aria(("label", "Toggle bottom"))["Bottom"],
    Ui.ToggleGroupItem.Value("left").Aria(("label", "Toggle left"))["Left"],
    Ui.ToggleGroupItem.Value("right").Aria(("label", "Toggle right"))["Right"]
]
```

## Vertical

Use `.Vertical` for vertical toggle groups.

<!-- example:toggle-group-vertical -->

```csharp
Ui.ToggleGroup.Value("bold", "italic").Multiple().Vertical.Spacing(1)[
    Ui.ToggleGroupItem.Value("bold").Aria(("label", "Toggle bold"))[Lucide.Bold],
    Ui.ToggleGroupItem.Value("italic").Aria(("label", "Toggle italic"))[Lucide.Italic],
    Ui.ToggleGroupItem.Value("underline").Aria(("label", "Toggle underline"))[Lucide.Underline]
]
```

## Disabled

<!-- example:toggle-group-disabled -->

```csharp
Ui.ToggleGroup.Disabled()[
    Ui.ToggleGroupItem.Value("bold").Aria(("label", "Toggle bold"))[Lucide.Bold],
    Ui.ToggleGroupItem.Value("italic").Aria(("label", "Toggle italic"))[Lucide.Italic],
    Ui.ToggleGroupItem.Value("strikethrough").Aria(("label", "Toggle strikethrough"))[Lucide.Underline]
]
```

## Custom

A custom toggle group example.

<!-- example:toggle-group-font-weight-selector *:data-[slot=field]:max-w-xs -->

```csharp
private string FontWeight { get; set; } = "normal";

protected override Component? Render() =>
    Ui.Field[
        Ui.FieldLabel["Font Weight"],
        Ui.ToggleGroup.Bind(() => FontWeight).Outline.Lg.Spacing(2)[
            Ui.ToggleGroupItem.Value("light").Class("flex size-16 flex-col items-center justify-center rounded-xl").Aria(("label", "Light"))[
                Span.Class("text-2xl leading-none font-light")["Aa"],
                Span.Class("text-xs text-muted-foreground")["Light"]
            ],
            Ui.ToggleGroupItem.Value("normal").Class("flex size-16 flex-col items-center justify-center rounded-xl").Aria(("label", "Normal"))[
                Span.Class("text-2xl leading-none font-normal")["Aa"],
                Span.Class("text-xs text-muted-foreground")["Normal"]
            ],
            Ui.ToggleGroupItem.Value("medium").Class("flex size-16 flex-col items-center justify-center rounded-xl").Aria(("label", "Medium"))[
                Span.Class("text-2xl leading-none font-medium")["Aa"],
                Span.Class("text-xs text-muted-foreground")["Medium"]
            ],
            Ui.ToggleGroupItem.Value("bold").Class("flex size-16 flex-col items-center justify-center rounded-xl").Aria(("label", "Bold"))[
                Span.Class("text-2xl leading-none font-bold")["Aa"],
                Span.Class("text-xs text-muted-foreground")["Bold"]
            ]
        ],
        Ui.FieldDescription[
            "Use ",
            Code.Class("rounded-md bg-muted px-1 py-0.5 font-mono")[$"font-{FontWeight}"],
            " to set the font weight."
        ]
    ];
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### ToggleGroup

shadcn's `ToggleGroup`: toggles of which one is pressed, or with `Multiple` several. Inside `Ui.Field.Bind(…)` it takes the field's member.

| Step | Takes | |
|---|---|---|
| `.Variant` | `.Outline` | Its items' colours. |
| `.Size` | `.Sm` `.Lg` | How tall its items are. |
| `.Spacing` | `int` | The room between its items, in quarters of a rem; 2 when unset. At 0 they stand as one piece. |
| `.Orientation` | `.Vertical` | Whether its items stand beside each other or under each other. |
| `.Multiple` | `bool` | Whether several may be pressed. Bound to a member, a collection does. |
| `.Value` | `string[]` | The items pressed at first, by their `Value`. |
| `.Disabled` | `bool` | Whether it takes no input. |
| `.Name` | `string` | What it is posted under, in a form of the browser's own. |
| `.Bind` | `Expression<Func<T>>` | The member it reads and writes. |
| `.Validate` | `Validator<T>` | A rule for the member, run when its value arrives. |
| `.AfterBind` | `Callback<T>` | Runs after the member was written. |
| `.OnChange` | `Callback<T>` | Runs with the new value, where the page keeps it. |

### ToggleGroupItem

shadcn's `ToggleGroupItem`: one toggle of the group.

| Step | Takes | |
|---|---|---|
| `.Value` | `object` | What the group's member holds while it is pressed; the words written inside when unset. |
| `.Disabled` | `bool` | Whether it can't be pressed. |
| `.Variant` | `.Outline` | How it is drawn. `default` when unset. |
| `.Size` | `.Sm` `.Lg` | How large it is. `default` when unset. |
