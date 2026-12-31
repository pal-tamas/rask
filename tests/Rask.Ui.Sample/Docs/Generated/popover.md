# Popover

Displays rich content in a portal, triggered by a button.

<!-- example:popover-demo -->

```csharp
Ui.Popover[
    Ui.PopoverTrigger[Ui.Button.Outline["Open popover"]],
    Ui.PopoverContent.Class("w-80")[
        Div.Class("grid gap-4")[
            Div.Class("space-y-2")[
                H4.Class("leading-none font-medium")["Dimensions"],
                P.Class("text-sm text-muted-foreground")["Set the dimensions for the layer."]
            ],
            Div.Class("grid gap-2")[
                Div.Class("grid grid-cols-3 items-center gap-4")[
                    Ui.Label.For("width")["Width"],
                    Ui.Input.Value("100%").Id("width").Class("col-span-2 h-8")
                ],
                Div.Class("grid grid-cols-3 items-center gap-4")[
                    Ui.Label.For("maxWidth")["Max. width"],
                    Ui.Input.Value("300px").Id("maxWidth").Class("col-span-2 h-8")
                ],
                Div.Class("grid grid-cols-3 items-center gap-4")[
                    Ui.Label.For("height")["Height"],
                    Ui.Input.Value("25px").Id("height").Class("col-span-2 h-8")
                ],
                Div.Class("grid grid-cols-3 items-center gap-4")[
                    Ui.Label.For("maxHeight")["Max. height"],
                    Ui.Input.Value("none").Id("maxHeight").Class("col-span-2 h-8")
                ]
            ]
        ]
    ]
]
```

## Usage

```csharp
Ui.Popover[
    Ui.PopoverTrigger[Ui.Button.Outline["Open Popover"]],
    Ui.PopoverContent[
        Ui.PopoverHeader[
            Ui.PopoverTitle["Title"],
            Ui.PopoverDescription["Description text here."]
        ]
    ]
]
```

A page that shuts it itself keeps whether it is open: `Ui.Popover.Open(Shown).OnOpenChange(open => Shown = open)`.

## Composition

Use the following composition to build a `Popover`:

```text
Popover
├── PopoverTrigger
└── PopoverContent
```

## Basic

A simple popover with a header, title, and description.

<!-- example:popover-basic -->

```csharp
Ui.Popover[
    Ui.PopoverTrigger[Ui.Button.Outline.Class("w-fit")["Open Popover"]],
    Ui.PopoverContent.Align(Ui.Align.Start)[
        Ui.PopoverHeader[
            Ui.PopoverTitle["Dimensions"],
            Ui.PopoverDescription["Set the dimensions for the layer."]
        ]
    ]
]
```

## Align

Use `.Align` on `PopoverContent` to control the horizontal alignment.

<!-- example:popover-alignments -->

```csharp
Div.Class("flex gap-6")[
    Ui.Popover[
        Ui.PopoverTrigger[Ui.Button.Outline.Sm["Start"]],
        Ui.PopoverContent.Align(Ui.Align.Start).Class("w-40")["Aligned to start"]
    ],
    Ui.Popover[
        Ui.PopoverTrigger[Ui.Button.Outline.Sm["Center"]],
        Ui.PopoverContent.Align(Ui.Align.Center).Class("w-40")["Aligned to center"]
    ],
    Ui.Popover[
        Ui.PopoverTrigger[Ui.Button.Outline.Sm["End"]],
        Ui.PopoverContent.Align(Ui.Align.End).Class("w-40")["Aligned to end"]
    ]
]
```

## With Form

A popover with form fields inside.

<!-- example:popover-form -->

```csharp
Ui.Popover[
    Ui.PopoverTrigger[Ui.Button.Outline["Open Popover"]],
    Ui.PopoverContent.Class("w-64").Align(Ui.Align.Start)[
        Ui.PopoverHeader[
            Ui.PopoverTitle["Dimensions"],
            Ui.PopoverDescription["Set the dimensions for the layer."]
        ],
        Ui.FieldGroup.Class("gap-4")[
            Ui.Field.Horizontal[
                Ui.FieldLabel.For("width").Class("w-1/2")["Width"],
                Ui.Input.Value("100%").Id("width")
            ],
            Ui.Field.Horizontal[
                Ui.FieldLabel.For("height").Class("w-1/2")["Height"],
                Ui.Input.Value("25px").Id("height")
            ]
        ]
    ]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Popover

shadcn's `Popover`. The browser opens and shuts it: its trigger, Escape and a press outside need no code.

| Step | Takes | |
|---|---|---|
| `.Open` | `bool` | Whether it is open, where the page keeps it; with `OnOpenChange`, which says when the reader opens and shuts it. |
| `.OnOpenChange` | `Callback<bool>` | Runs as the reader opens and shuts it. |

### PopoverTrigger

shadcn's `PopoverTrigger`: what opens it: the button written inside, or a plain one around its words.

### PopoverContent

shadcn's `PopoverContent`.

| Step | Takes | |
|---|---|---|
| `.Align` | `.Start` `.Center` `.End` | Which edge of what opened it that it lines up with. `center` when unset. |
| `.AlignOffset` | `int` | How many pixels it is moved along what opened it. `0` when unset. |
| `.Side` | `.Top` `.Right` `.Bottom` `.Left` | The side of what opened it that it opens on. `bottom` when unset. |
| `.SideOffset` | `int` | How many pixels it keeps from what opened it. `4` when unset. |

### PopoverHeader

shadcn's `PopoverHeader`: a `<div>`.

### PopoverTitle

shadcn's `PopoverTitle`: a `<h2>`.

### PopoverDescription

shadcn's `PopoverDescription`: a `<p>`.
