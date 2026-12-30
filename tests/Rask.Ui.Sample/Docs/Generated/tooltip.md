# Tooltip

A popup that displays information related to an element when the element receives keyboard focus or the mouse hovers over it.

<!-- example:tooltip-demo -->

```csharp
Ui.Tooltip[
    Ui.TooltipTrigger[Ui.Button.Outline["Hover"]],
    Ui.TooltipContent[
        P["Add to library"]
    ]
]
```

## Usage

```csharp
Ui.Tooltip[
    Ui.TooltipTrigger["Hover"],
    Ui.TooltipContent[
        P["Add to library"]
    ]
]
```

It describes its trigger to assistive tech. A button with an icon alone needs a name of its own besides.

## Composition

Use the following composition to build a `Tooltip`:

```text
Tooltip
├── TooltipTrigger
└── TooltipContent
```

## Side

Use `.Side` to change the position of the tooltip.

<!-- example:tooltip-sides -->

```csharp
Div.Class("flex flex-wrap gap-2")[
    new[] { "left", "top", "bottom", "right" }.Select(side => Ui.Tooltip.Key(side)[
        Ui.TooltipTrigger[Ui.Button.Outline.Class("w-fit capitalize")[side]],
        Ui.TooltipContent.Side(side switch { "left" => Ui.Side.Left, "top" => Ui.Side.Top, "right" => Ui.Side.Right, _ => Ui.Side.Bottom })[
            P["Add to library"]
        ]
    ])
]
```

## With Keyboard Shortcut

<!-- example:tooltip-keyboard -->

```csharp
Ui.Tooltip[
    Ui.TooltipTrigger[Ui.Button.Outline.IconSm[Lucide.Save]],
    Ui.TooltipContent[
        "Save Changes ",
        Ui.Kbd["S"]
    ]
]
```

## Disabled Button

Show a tooltip on a disabled button by wrapping it with a span.

<!-- example:tooltip-disabled -->

```csharp
Ui.Tooltip[
    Ui.TooltipTrigger[
        Span.Class("inline-block w-fit")[
            Ui.Button.Outline.Disabled()["Disabled"]
        ]
    ],
    Ui.TooltipContent[
        P["This feature is currently unavailable"]
    ]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Tooltip

shadcn's `Tooltip`: a word on what the pointer is over, or the keyboard is on.

### TooltipTrigger

shadcn's `TooltipTrigger`: the button written inside, or a plain one around its words.

### TooltipContent

shadcn's `TooltipContent`: the words.

| Step | Takes | |
|---|---|---|
| `.Side` | `.Top` `.Right` `.Bottom` `.Left` | The side of what opened it that it opens on. `top` when unset. |
| `.SideOffset` | `int` | How many pixels it keeps from what opened it. `4` when unset. |
| `.Align` | `.Start` `.Center` `.End` | Which edge of what opened it that it lines up with. `center` when unset. |
| `.AlignOffset` | `int` | How many pixels it is moved along what opened it. `0` when unset. |
