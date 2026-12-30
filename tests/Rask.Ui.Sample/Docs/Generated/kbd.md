# Kbd

Used to display textual user input from keyboard.

<!-- example:kbd-demo -->

```csharp
Div.Class("flex flex-col items-center gap-4")[
    Ui.KbdGroup[
        Ui.Kbd["⌘"],
        Ui.Kbd["⇧"],
        Ui.Kbd["⌥"],
        Ui.Kbd["⌃"]
    ],
    Ui.KbdGroup[
        Ui.Kbd["Ctrl"],
        Span["+"],
        Ui.Kbd["B"]
    ]
]
```

## Usage

```csharp
Ui.Kbd["Ctrl"]
```

## Composition

Use the following composition to build `Kbd` and `KbdGroup`:

```text
Kbd
KbdGroup
├── Kbd
└── Kbd
```

## Group

Use the `KbdGroup` component to group keyboard keys together.

<!-- example:kbd-group -->

```csharp
Div.Class("flex flex-col items-center gap-4")[
    P.Class("text-sm text-muted-foreground")[
        "Use",
        " ",
        Ui.KbdGroup[
            Ui.Kbd["Ctrl + B"],
            Ui.Kbd["Ctrl + K"]
        ],
        " ",
        "to open the command palette"
    ]
]
```

## Button

Use the `Kbd` component inside a `Button` component to display a keyboard key inside a button.

<!-- example:kbd-button -->

```csharp
Ui.Button.Outline[
    "Accept",
    " ",
    Ui.Kbd.Class("translate-x-0.5")["⏎"]
]
```

## Tooltip

You can use the `Kbd` component inside a `Tooltip` component to display a tooltip with a keyboard key.

<!-- example:kbd-tooltip -->

```csharp
Div.Class("flex flex-wrap gap-4")[
    Ui.ButtonGroup[
        Ui.Tooltip[
            Ui.TooltipTrigger[Ui.Button.Outline["Save"]],
            Ui.TooltipContent[
                "Save Changes ",
                Ui.Kbd["S"]
            ]
        ],
        Ui.Tooltip[
            Ui.TooltipTrigger[Ui.Button.Outline["Print"]],
            Ui.TooltipContent[
                "Print Document",
                " ",
                Ui.KbdGroup[
                    Ui.Kbd["Ctrl"],
                    Ui.Kbd["P"]
                ]
            ]
        ]
    ]
]
```

## Input Group

You can use the `Kbd` component inside a `InputGroupAddon` component to display a keyboard key inside an input group.

<!-- example:kbd-input-group -->

```csharp
Div.Class("flex w-full max-w-xs flex-col gap-6")[
    Ui.InputGroup[
        Ui.InputGroupInput.Placeholder("Search..."),
        Ui.InputGroupAddon[Lucide.Search],
        Ui.InputGroupAddon.InlineEnd[
            Ui.Kbd["⌘"],
            Ui.Kbd["K"]
        ]
    ]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Kbd

shadcn's `Kbd`: a `<kbd>`.

Use the `Kbd` component to display a keyboard key.

```csharp
Ui.Kbd["Ctrl"]
```

### KbdGroup

shadcn's `KbdGroup`: a `<kbd>`.

Use the `KbdGroup` component to group `Kbd` components together.

```csharp
Ui.KbdGroup[
    Ui.Kbd["Ctrl"],
    Ui.Kbd["B"]
]
```
