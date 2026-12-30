# Collapsible

An interactive component which expands/collapses a panel.

<!-- example:collapsible-demo -->

```csharp
private bool IsOpen { get; set; }

protected override Component? Render() =>
    Ui.Collapsible.Bind(() => IsOpen).Class("flex w-[350px] flex-col gap-2")[
        Div.Class("flex items-center justify-between gap-4 px-4")[
            H4.Class("text-sm font-semibold")["Order #4189"],
            Ui.CollapsibleTrigger[
                Ui.Button.Ghost.Icon.Class("size-8")[
                    Lucide.ChevronsUpDown,
                    Span.Class("sr-only")["Toggle details"]
                ]
            ]
        ],
        Div.Class("flex items-center justify-between rounded-md border px-4 py-2 text-sm")[
            Span.Class("text-muted-foreground")["Status"],
            Span.Class("font-medium")["Shipped"]
        ],
        Ui.CollapsibleContent.Class("flex flex-col gap-2")[
            Div.Class("rounded-md border px-4 py-2 text-sm")[
                P.Class("font-medium")["Shipping address"],
                P.Class("text-muted-foreground")["100 Market St, San Francisco"]
            ],
            Div.Class("rounded-md border px-4 py-2 text-sm")[
                P.Class("font-medium")["Items"],
                P.Class("text-muted-foreground")["2x Studio Headphones"]
            ]
        ]
    ];
```

## Usage

```csharp
Ui.Collapsible[
    Ui.CollapsibleTrigger["Can I use this in my project?"],
    Ui.CollapsibleContent["Yes. Free to use for personal and commercial projects. No attribution required."]
]
```

Opening is the browser's, with no round trip. `Bind` or `OnOpenChange` hears whether it is open; with neither, the page isn't told.

## Composition

Use the following composition to build a `Collapsible`:

```text
Collapsible
├── CollapsibleTrigger
└── CollapsibleContent
```

## Controlled State

```csharp
private bool Open { get; set; }

protected override Component? Render() =>
    Ui.Collapsible.Bind(() => Open)[
        Ui.CollapsibleTrigger["Toggle"],
        Ui.CollapsibleContent["Content"]
    ];
```

Bound, the member is written as the reader opens and shuts it, and opens or shuts it when the page writes it.

## Basic

<!-- example:collapsible-basic -->

```csharp
Ui.Card.Class("mx-auto w-full max-w-sm")[
    Ui.CardContent[
        Ui.Collapsible.Class("rounded-md data-open:bg-muted")[
            Ui.CollapsibleTrigger[
                Ui.Button.Ghost.Class("w-full")[
                    "Product details",
                    Lucide.ChevronDown.Class("ml-auto group-data-panel-open/button:rotate-180")
                ]
            ],
            Ui.CollapsibleContent.Class("flex flex-col items-start gap-2 p-2.5 pt-0 text-sm")[
                Div["This panel can be expanded or collapsed to reveal additional content."],
                Ui.Button.Xs["Learn More"]
            ]
        ]
    ]
]
```

## Settings Panel

Use a trigger button to reveal additional settings.

<!-- example:collapsible-settings -->

```csharp
private bool IsOpen { get; set; }

protected override Component? Render() =>
    Ui.Card.Sm.Class("mx-auto w-full max-w-xs")[
        Ui.CardHeader[
            Ui.CardTitle["Radius"],
            Ui.CardDescription["Set the corner radius of the element."]
        ],
        Ui.CardContent[
            Ui.Collapsible.Bind(() => IsOpen).Class("flex items-start gap-2")[
                Ui.FieldGroup.Class("grid w-full grid-cols-2 gap-2")[
                    Ui.Field[
                        Ui.FieldLabel.For("radius-x").Class("sr-only")["Radius X"],
                        Ui.Input.Value(0).Id("radius").Placeholder("0")
                    ],
                    Ui.Field[
                        Ui.FieldLabel.For("radius-y").Class("sr-only")["Radius Y"],
                        Ui.Input.Value(0).Id("radius").Placeholder("0")
                    ],
                    Ui.CollapsibleContent.Class("col-span-full grid grid-cols-subgrid gap-2")[
                        Ui.Field[
                            Ui.FieldLabel.For("radius-x").Class("sr-only")["Radius X"],
                            Ui.Input.Value(0).Id("radius").Placeholder("0")
                        ],
                        Ui.Field[
                            Ui.FieldLabel.For("radius-y").Class("sr-only")["Radius Y"],
                            Ui.Input.Value(0).Id("radius").Placeholder("0")
                        ]
                    ]
                ],
                Ui.CollapsibleTrigger[Ui.Button.Outline.Icon[IsOpen ? Lucide.Minimize : Lucide.Maximize]]
            ]
        ]
    ];
```

## File Tree

Use nested collapsibles to build a file tree.

<!-- example:collapsible-file-tree min-h-[36rem] -->

```csharp
private static FileTreeItem[] FileTree =>
[
    new("components", [
        new("ui", [new("button.tsx"), new("card.tsx"), new("dialog.tsx"), new("input.tsx"), new("select.tsx"), new("table.tsx")]),
        new("login-form.tsx"),
        new("register-form.tsx"),
    ]),
    new("lib", [new("utils.ts"), new("cn.ts"), new("api.ts")]),
    new("hooks", [new("use-media-query.ts"), new("use-debounce.ts"), new("use-local-storage.ts")]),
    new("types", [new("index.d.ts"), new("api.d.ts")]),
    new("public", [new("favicon.ico"), new("logo.svg"), new("images")]),
    new("app.tsx"),
    new("layout.tsx"),
    new("globals.css"),
    new("package.json"),
    new("tsconfig.json"),
    new("README.md"),
    new(".gitignore"),
];

protected override Component? Render() =>
    Ui.Card.Sm.Class("mx-auto w-full max-w-[16rem] gap-2")[
        Ui.CardHeader[
            Ui.Tabs.Value("explorer")[
                Ui.TabsList.Class("w-full")[
                    Ui.TabsTrigger.Value("explorer")["Explorer"],
                    Ui.TabsTrigger.Value("settings")["Outline"]
                ]
            ]
        ],
        Ui.CardContent[
            Div.Class("flex flex-col gap-1")[FileTree.Select(RenderItem)]
        ]
    ];

private static Component RenderItem(FileTreeItem fileItem) =>
    fileItem.Items is not null
        ? Ui.Collapsible.Key(fileItem.Name)[
            Ui.CollapsibleTrigger[
                Ui.Button.Ghost.Sm.Class("group w-full justify-start transition-none hover:bg-accent hover:text-accent-foreground")[
                    Lucide.ChevronRight.Class("transition-transform group-aria-expanded:rotate-90"),
                    Lucide.Folder,
                    fileItem.Name
                ]
            ],
            Ui.CollapsibleContent.Class("mt-1 ml-5")[
                Div.Class("flex flex-col gap-1")[fileItem.Items.Select(RenderItem)]
            ]
        ]
        : Ui.Button.Key(fileItem.Name).Link.Sm.Class("w-full justify-start gap-2 text-foreground")[
            Lucide.File,
            Span[fileItem.Name]
        ];

private sealed record FileTreeItem(string Name, FileTreeItem[]? Items = null);
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Collapsible

shadcn's `Collapsible`: a button that shows and hides a part of the page. The two may stand anywhere inside it.

| Step | Takes | |
|---|---|---|
| `.Open` | `bool` | Whether it is open at first, or, where `OnOpenChange` is heard, now. |
| `.Bind` | `Expression<Func<bool>>` | The member that says whether it is open. |
| `.OnOpenChange` | `Callback<bool>` | Runs with whether it is open, once that changed. |
| `.Disabled` | `bool` | Whether it can't be opened or closed. |

### CollapsibleTrigger

shadcn's `CollapsibleTrigger`: the button written inside, or a plain one around its words.

### CollapsibleContent

shadcn's `CollapsibleContent`: what is shown and hidden.
