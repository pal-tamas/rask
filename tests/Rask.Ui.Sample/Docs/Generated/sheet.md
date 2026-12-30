# Sheet

Extends the Dialog component to display content that complements the main content of the screen.

<!-- example:sheet-demo -->

```csharp
Ui.Sheet[
    Ui.SheetTrigger[Ui.Button.Outline["Open"]],
    Ui.SheetContent[
        Ui.SheetHeader[
            Ui.SheetTitle["Edit profile"],
            Ui.SheetDescription["Make changes to your profile here. Click save when you're done."]
        ],
        Div.Class("grid flex-1 auto-rows-min gap-6 px-4")[
            Div.Class("grid gap-3")[
                Ui.Label.For("sheet-demo-name")["Name"],
                Ui.Input.Value("Pedro Duarte").Id("sheet-demo-name")
            ],
            Div.Class("grid gap-3")[
                Ui.Label.For("sheet-demo-username")["Username"],
                Ui.Input.Value("@peduarte").Id("sheet-demo-username")
            ]
        ],
        Ui.SheetFooter[
            Ui.Button.Submit["Save changes"],
            Ui.SheetClose[Ui.Button.Outline["Close"]]
        ]
    ]
]
```

## Usage

```csharp
Ui.Sheet[
    Ui.SheetTrigger["Open"],
    Ui.SheetContent[
        Ui.SheetHeader[
            Ui.SheetTitle["Are you absolutely sure?"],
            Ui.SheetDescription["This action cannot be undone."]
        ]
    ]
]
```

## Composition

Use the following composition to build a `Sheet`:

```text
Sheet
├── SheetTrigger
└── SheetContent
    ├── SheetHeader
    │   ├── SheetTitle
    │   └── SheetDescription
    └── SheetFooter
```

## Side

Use `.Side` on `SheetContent` to set the edge of the screen where the sheet appears. Values are `top`, `right`, `bottom`, or `left`.

<!-- example:sheet-side -->

```csharp
protected override Component? Render() =>
    Div.Class("flex flex-wrap gap-2")[
        Side("Top", Ui.SheetContent.Top), Side("Right", Ui.SheetContent), Side("Bottom", Ui.SheetContent.Bottom), Side("Left", Ui.SheetContent.Left)
    ];

private static Component Side(string name, UiSheetContent content) =>
    Ui.Sheet.Key(name)[
        Ui.SheetTrigger[Ui.Button.Outline[name]],
        content.Class("data-[side=bottom]:max-h-[50vh] data-[side=top]:max-h-[50vh]")[
            Ui.SheetHeader[
                Ui.SheetTitle["Edit profile"],
                Ui.SheetDescription["Make changes to your profile here. Click save when you're done."]
            ],
            Div.Class("no-scrollbar overflow-y-auto px-4")[
                Enumerable.Range(0, 10).Select(i => P.Key(i).Class("mb-2 leading-relaxed")["Lorem ipsum dolor sit amet, consectetur adipiscing elit."])
            ],
            Ui.SheetFooter[Ui.Button["Save changes"], Ui.SheetClose[Ui.Button.Outline["Cancel"]]]
        ]
    ];
```

## No Close Button

Use `.ShowCloseButton(false)` on `SheetContent` to hide the close button.

<!-- example:sheet-no-close-button -->

```csharp
Ui.Sheet[
    Ui.SheetTrigger[Ui.Button.Outline["Open Sheet"]],
    Ui.SheetContent.ShowCloseButton(false)[
        Ui.SheetHeader[
            Ui.SheetTitle["No Close Button"],
            Ui.SheetDescription["This sheet doesn't have a close button in the top-right corner. Click outside to close."]
        ]
    ]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Sheet

shadcn's `Sheet`: a panel that comes in from the side of the screen.

| Step | Takes | |
|---|---|---|
| `.Open` | `bool` | Whether it is open, where the page decides it. |
| `.OnClose` | `Callback` | Runs when it has closed: Escape, the cross, a press outside, a `Close` part. |

### SheetTrigger

shadcn's `SheetTrigger`: what opens it: the button written inside, or a plain one around its words.

### SheetClose

shadcn's `SheetClose`: what closes the dialog it stands in: the button written inside, or a plain one around its words.

### SheetOverlay

shadcn's `SheetOverlay`.

### SheetContent

shadcn's `SheetContent`: the window of an overlay, with the dimmed page behind it. Written only to say something of it: its side, its size.

| Step | Takes | |
|---|---|---|
| `.Side` | `.Top` `.Bottom` `.Left` | The side of the screen it comes from. `right` when unset. |
| `.ShowCloseButton` | `bool` | Whether it has a button that closes it. `true` when unset. |

### SheetHeader

shadcn's `SheetHeader`: a `<div>`.

### SheetFooter

shadcn's `SheetFooter`: a `<div>`.

### SheetTitle

shadcn's `SheetTitle`: a `<h2>`.

### SheetDescription

shadcn's `SheetDescription`: a `<p>`.
