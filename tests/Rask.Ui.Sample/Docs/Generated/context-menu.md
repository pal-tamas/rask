# Context Menu

Displays a menu of actions triggered by a right click.

<!-- example:context-menu-demo -->

```csharp
Ui.ContextMenu[
    Ui.ContextMenuTrigger.Class("flex aspect-video w-full max-w-xs items-center justify-center rounded-xl border border-dashed text-sm")[
        Span.Class("hidden pointer-fine:inline-block")["Right click here"],
        Span.Class("hidden pointer-coarse:inline-block")["Long press here"]
    ],
    Ui.ContextMenuContent.Class("w-48")[
        Ui.ContextMenuGroup[
            Ui.ContextMenuItem[
                "Back",
                Ui.ContextMenuShortcut[
                    "⌘["
                ]
            ],
            Ui.ContextMenuItem.Disabled()[
                "Forward",
                Ui.ContextMenuShortcut["⌘]"]
            ],
            Ui.ContextMenuItem[
                "Reload",
                Ui.ContextMenuShortcut["⌘R"]
            ],
            Ui.ContextMenuSub[
                Ui.ContextMenuSubTrigger["More Tools"],
                Ui.ContextMenuSubContent.Class("w-44")[
                    Ui.ContextMenuGroup[
                        Ui.ContextMenuItem["Save Page..."],
                        Ui.ContextMenuItem["Create Shortcut..."],
                        Ui.ContextMenuItem["Name Window..."]
                    ],
                    Ui.ContextMenuSeparator,
                    Ui.ContextMenuGroup[
                        Ui.ContextMenuItem["Developer Tools"]
                    ],
                    Ui.ContextMenuSeparator,
                    Ui.ContextMenuGroup[
                        Ui.ContextMenuItem.Destructive["Delete"]
                    ]
                ]
            ]
        ],
        Ui.ContextMenuSeparator,
        Ui.ContextMenuGroup[
            Ui.ContextMenuCheckboxItem.Checked()["Show Bookmarks"],
            Ui.ContextMenuCheckboxItem["Show Full URLs"]
        ],
        Ui.ContextMenuSeparator,
        Ui.ContextMenuGroup[
            Ui.ContextMenuRadioGroup.Value("pedro")[
                Ui.ContextMenuLabel["People"],
                Ui.ContextMenuRadioItem.Value("pedro")["Pedro Duarte"],
                Ui.ContextMenuRadioItem.Value("colm")["Colm Tuite"]
            ]
        ]
    ]
]
```

## Usage

```csharp
Ui.ContextMenu[
    Ui.ContextMenuTrigger["Right click here"],
    Ui.ContextMenuContent[
        Ui.ContextMenuItem["Profile"],
        Ui.ContextMenuItem["Billing"],
        Ui.ContextMenuItem["Team"],
        Ui.ContextMenuItem["Subscription"]
    ]
]
```

A phone has no right click, and nothing says the menu is there: offer what it does somewhere else as well.

## Composition

Use the following composition to build a `ContextMenu`:

```text
ContextMenu
├── ContextMenuTrigger
└── ContextMenuContent
    ├── ContextMenuGroup
    │   ├── ContextMenuLabel
    │   ├── ContextMenuItem
    │   └── ContextMenuItem
    ├── ContextMenuSeparator
    ├── ContextMenuGroup
    │   ├── ContextMenuLabel
    │   ├── ContextMenuCheckboxItem
    │   └── ContextMenuCheckboxItem
    ├── ContextMenuSeparator
    ├── ContextMenuGroup
    │   ├── ContextMenuLabel
    │   └── ContextMenuRadioGroup
    │       ├── ContextMenuRadioItem
    │       └── ContextMenuRadioItem
    └── ContextMenuSub
        ├── ContextMenuSubTrigger
        └── ContextMenuSubContent
            └── ContextMenuGroup
                ├── ContextMenuItem
                └── ContextMenuItem
```

## Basic

A simple context menu with a few actions.

<!-- example:context-menu-basic -->

```csharp
Ui.ContextMenu[
    Ui.ContextMenuTrigger.Class("flex aspect-video w-full max-w-xs items-center justify-center rounded-xl border border-dashed text-sm")[
        Span.Class("hidden pointer-fine:inline-block")["Right click here"],
        Span.Class("hidden pointer-coarse:inline-block")["Long press here"]
    ],
    Ui.ContextMenuContent[
        Ui.ContextMenuGroup[
            Ui.ContextMenuItem["Back"],
            Ui.ContextMenuItem.Disabled()["Forward"],
            Ui.ContextMenuItem["Reload"]
        ]
    ]
]
```

## Submenu

Use `ContextMenuSub` to nest secondary actions.

<!-- example:context-menu-submenu -->

```csharp
Ui.ContextMenu[
    Ui.ContextMenuTrigger.Class("flex aspect-video w-full max-w-xs items-center justify-center rounded-xl border border-dashed text-sm")[
        Span.Class("hidden pointer-fine:inline-block")["Right click here"],
        Span.Class("hidden pointer-coarse:inline-block")["Long press here"]
    ],
    Ui.ContextMenuContent[
        Ui.ContextMenuGroup[
            Ui.ContextMenuItem[
                "Copy",
                Ui.ContextMenuShortcut["⌘C"]
            ],
            Ui.ContextMenuItem[
                "Cut",
                Ui.ContextMenuShortcut["⌘X"]
            ]
        ],
        Ui.ContextMenuSub[
            Ui.ContextMenuSubTrigger["More Tools"],
            Ui.ContextMenuSubContent[
                Ui.ContextMenuGroup[
                    Ui.ContextMenuItem["Save Page..."],
                    Ui.ContextMenuItem["Create Shortcut..."],
                    Ui.ContextMenuItem["Name Window..."]
                ],
                Ui.ContextMenuSeparator,
                Ui.ContextMenuGroup[
                    Ui.ContextMenuItem["Developer Tools"]
                ],
                Ui.ContextMenuSeparator,
                Ui.ContextMenuGroup[
                    Ui.ContextMenuItem.Destructive["Delete"]
                ]
            ]
        ]
    ]
]
```

## Shortcuts

Add `ContextMenuShortcut` to show keyboard hints.

<!-- example:context-menu-shortcuts -->

```csharp
Ui.ContextMenu[
    Ui.ContextMenuTrigger.Class("flex aspect-video w-full max-w-xs items-center justify-center rounded-xl border border-dashed text-sm")[
        Span.Class("hidden pointer-fine:inline-block")["Right click here"],
        Span.Class("hidden pointer-coarse:inline-block")["Long press here"]
    ],
    Ui.ContextMenuContent[
        Ui.ContextMenuGroup[
            Ui.ContextMenuItem[
                "Back",
                Ui.ContextMenuShortcut[
                    "⌘["
                ]
            ],
            Ui.ContextMenuItem.Disabled()[
                "Forward",
                Ui.ContextMenuShortcut["⌘]"]
            ],
            Ui.ContextMenuItem[
                "Reload",
                Ui.ContextMenuShortcut["⌘R"]
            ]
        ],
        Ui.ContextMenuSeparator,
        Ui.ContextMenuGroup[
            Ui.ContextMenuItem[
                "Save",
                Ui.ContextMenuShortcut["⌘S"]
            ],
            Ui.ContextMenuItem[
                "Save As...",
                Ui.ContextMenuShortcut["⇧⌘S"]
            ]
        ]
    ]
]
```

## Groups

Group related actions and separate them with dividers.

<!-- example:context-menu-groups -->

```csharp
Ui.ContextMenu[
    Ui.ContextMenuTrigger.Class("flex aspect-video w-full max-w-xs items-center justify-center rounded-xl border border-dashed text-sm")[
        Span.Class("hidden pointer-fine:inline-block")["Right click here"],
        Span.Class("hidden pointer-coarse:inline-block")["Long press here"]
    ],
    Ui.ContextMenuContent[
        Ui.ContextMenuGroup[
            Ui.ContextMenuLabel["File"],
            Ui.ContextMenuItem[
                "New File",
                Ui.ContextMenuShortcut["⌘N"]
            ],
            Ui.ContextMenuItem[
                "Open File",
                Ui.ContextMenuShortcut["⌘O"]
            ],
            Ui.ContextMenuItem[
                "Save",
                Ui.ContextMenuShortcut["⌘S"]
            ]
        ],
        Ui.ContextMenuSeparator,
        Ui.ContextMenuGroup[
            Ui.ContextMenuLabel["Edit"],
            Ui.ContextMenuItem[
                "Undo",
                Ui.ContextMenuShortcut["⌘Z"]
            ],
            Ui.ContextMenuItem[
                "Redo",
                Ui.ContextMenuShortcut["⇧⌘Z"]
            ]
        ],
        Ui.ContextMenuSeparator,
        Ui.ContextMenuGroup[
            Ui.ContextMenuItem[
                "Cut",
                Ui.ContextMenuShortcut["⌘X"]
            ],
            Ui.ContextMenuItem[
                "Copy",
                Ui.ContextMenuShortcut["⌘C"]
            ],
            Ui.ContextMenuItem[
                "Paste",
                Ui.ContextMenuShortcut["⌘V"]
            ]
        ],
        Ui.ContextMenuSeparator,
        Ui.ContextMenuGroup[
            Ui.ContextMenuItem.Destructive[
                "Delete",
                Ui.ContextMenuShortcut["⌫"]
            ]
        ]
    ]
]
```

## Icons

Combine icons with labels for quick scanning.

<!-- example:context-menu-icons -->

```csharp
Ui.ContextMenu[
    Ui.ContextMenuTrigger.Class("flex aspect-video w-full max-w-xs items-center justify-center rounded-xl border border-dashed text-sm")[
        Span.Class("hidden pointer-fine:inline-block")["Right click here"],
        Span.Class("hidden pointer-coarse:inline-block")["Long press here"]
    ],
    Ui.ContextMenuContent[
        Ui.ContextMenuGroup[
            Ui.ContextMenuItem[Lucide.Copy, "Copy"],
            Ui.ContextMenuItem[Lucide.Scissors, "Cut"],
            Ui.ContextMenuItem[Lucide.ClipboardPaste, "Paste"]
        ],
        Ui.ContextMenuSeparator,
        Ui.ContextMenuGroup[
            Ui.ContextMenuItem.Destructive[Lucide.Trash, "Delete"]
        ]
    ]
]
```

## Checkboxes

Use `ContextMenuCheckboxItem` for toggles.

<!-- example:context-menu-checkboxes -->

```csharp
Ui.ContextMenu[
    Ui.ContextMenuTrigger.Class("flex aspect-video w-full max-w-xs items-center justify-center rounded-xl border border-dashed text-sm")[
        Span.Class("hidden pointer-fine:inline-block")["Right click here"],
        Span.Class("hidden pointer-coarse:inline-block")["Long press here"]
    ],
    Ui.ContextMenuContent[
        Ui.ContextMenuGroup[
            Ui.ContextMenuCheckboxItem["Show Bookmarks Bar"],
            Ui.ContextMenuCheckboxItem["Show Full URLs"],
            Ui.ContextMenuCheckboxItem["Show Developer Tools"]
        ]
    ]
]
```

## Radio

Use `ContextMenuRadioItem` for exclusive choices.

<!-- example:context-menu-radio -->

```csharp
private string User { get; set; } = "pedro";
private string Theme { get; set; } = "light";

protected override Component? Render() =>
    Ui.ContextMenu[
        Ui.ContextMenuTrigger.Class("flex aspect-video w-full max-w-xs items-center justify-center rounded-xl border border-dashed text-sm")[
            Span.Class("hidden pointer-fine:inline-block")["Right click here"],
            Span.Class("hidden pointer-coarse:inline-block")["Long press here"]
        ],
        Ui.ContextMenuContent[
            Ui.ContextMenuGroup[
                Ui.ContextMenuLabel["People"],
                Ui.ContextMenuRadioGroup.Bind(() => User)[
                    Ui.ContextMenuRadioItem.Value("pedro")["Pedro Duarte"],
                    Ui.ContextMenuRadioItem.Value("colm")["Colm Tuite"]
                ]
            ],
            Ui.ContextMenuSeparator,
            Ui.ContextMenuGroup[
                Ui.ContextMenuLabel["Theme"],
                Ui.ContextMenuRadioGroup.Bind(() => Theme)[
                    Ui.ContextMenuRadioItem.Value("light")["Light"],
                    Ui.ContextMenuRadioItem.Value("dark")["Dark"],
                    Ui.ContextMenuRadioItem.Value("system")["System"]
                ]
            ]
        ]
    ];
```

## Destructive

Use `.Destructive` to style the menu item as destructive.

<!-- example:context-menu-destructive -->

```csharp
Ui.ContextMenu[
    Ui.ContextMenuTrigger.Class("flex aspect-video w-full max-w-xs items-center justify-center rounded-xl border border-dashed text-sm")[
        Span.Class("hidden pointer-fine:inline-block")["Right click here"],
        Span.Class("hidden pointer-coarse:inline-block")["Long press here"]
    ],
    Ui.ContextMenuContent[
        Ui.ContextMenuGroup[
            Ui.ContextMenuItem[Lucide.Pencil, "Edit"],
            Ui.ContextMenuItem[Lucide.Share, "Share"]
        ],
        Ui.ContextMenuSeparator,
        Ui.ContextMenuGroup[
            Ui.ContextMenuItem.Destructive[Lucide.Trash, "Delete"]
        ]
    ]
]
```

## Sides

Control submenu placement with `.Side` and `.Align`.

<!-- example:context-menu-sides -->

```csharp
Div.Class("grid w-full max-w-sm grid-cols-2 gap-4")[
    Ui.ContextMenu[
        Ui.ContextMenuTrigger.Class("flex aspect-video w-full max-w-xs items-center justify-center rounded-xl border border-dashed text-sm")[
            Span.Class("hidden pointer-fine:inline-block")["Right click (top)"],
            Span.Class("hidden pointer-coarse:inline-block")["Long press (top)"]
        ],
        Ui.ContextMenuContent.Side(Ui.Side.Top)[
            Ui.ContextMenuGroup[
                Ui.ContextMenuItem["Back"],
                Ui.ContextMenuItem["Forward"],
                Ui.ContextMenuItem["Reload"]
            ]
        ]
    ],
    Ui.ContextMenu[
        Ui.ContextMenuTrigger.Class("flex aspect-video w-full max-w-xs items-center justify-center rounded-xl border border-dashed text-sm")[
            Span.Class("hidden pointer-fine:inline-block")["Right click (right)"],
            Span.Class("hidden pointer-coarse:inline-block")["Long press (right)"]
        ],
        Ui.ContextMenuContent.Side(Ui.Side.Right)[
            Ui.ContextMenuGroup[
                Ui.ContextMenuItem["Back"],
                Ui.ContextMenuItem["Forward"],
                Ui.ContextMenuItem["Reload"]
            ]
        ]
    ],
    Ui.ContextMenu[
        Ui.ContextMenuTrigger.Class("flex aspect-video w-full max-w-xs items-center justify-center rounded-xl border border-dashed text-sm")[
            Span.Class("hidden pointer-fine:inline-block")["Right click (bottom)"],
            Span.Class("hidden pointer-coarse:inline-block")["Long press (bottom)"]
        ],
        Ui.ContextMenuContent.Side(Ui.Side.Bottom)[
            Ui.ContextMenuGroup[
                Ui.ContextMenuItem["Back"],
                Ui.ContextMenuItem["Forward"],
                Ui.ContextMenuItem["Reload"]
            ]
        ]
    ],
    Ui.ContextMenu[
        Ui.ContextMenuTrigger.Class("flex aspect-video w-full max-w-xs items-center justify-center rounded-xl border border-dashed text-sm")[
            Span.Class("hidden pointer-fine:inline-block")["Right click (left)"],
            Span.Class("hidden pointer-coarse:inline-block")["Long press (left)"]
        ],
        Ui.ContextMenuContent.Side(Ui.Side.Left)[
            Ui.ContextMenuGroup[
                Ui.ContextMenuItem["Back"],
                Ui.ContextMenuItem["Forward"],
                Ui.ContextMenuItem["Reload"]
            ]
        ]
    ]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### ContextMenu

shadcn's `ContextMenu`: a menu where the reader right-clicks, or asks for it with the keyboard's menu key.

### ContextMenuTrigger

shadcn's `ContextMenuTrigger`.

### ContextMenuContent

shadcn's `ContextMenuContent`: the menu at the pointer. It turns to the other side where there is no room.

| Step | Takes | |
|---|---|---|
| `.Align` | `.Start` `.Center` `.End` | Which edge of what opened it that it lines up with. `start` when unset. |
| `.AlignOffset` | `int` | How many pixels it is moved along what opened it. `4` when unset. |
| `.Side` | `.Top` `.Right` `.Bottom` `.Left` | The side of what opened it that it opens on. `right` when unset. |
| `.SideOffset` | `int` | How many pixels it keeps from what opened it. `0` when unset. |

### ContextMenuGroup

shadcn's `ContextMenuGroup`: a `<div>`.

### ContextMenuLabel

shadcn's `ContextMenuLabel`: a `<div>`.

| Step | Takes | |
|---|---|---|
| `.Inset` | `bool` | Whether it is indented, in line with rows that have an icon. |

### ContextMenuItem

shadcn's `ContextMenuItem`: a row that runs something, or, with an `Href`, goes somewhere. The runtime's arrows, letters and Enter reach it.

| Step | Takes | |
|---|---|---|
| `.Inset` | `bool` | Whether its words are indented, in line with rows that have an icon. |
| `.Variant` | `.Destructive` | How it is drawn: `.Destructive` for what can't be undone. `default` when unset. |
| `.Disabled` | `bool` | Whether it is shown and can't be chosen. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### ContextMenuSub

shadcn's `ContextMenuSub`: a row and the menu that opens beside it.

### ContextMenuSubTrigger

shadcn's `ContextMenuSubTrigger`: the row that opens a menu beside it.

| Step | Takes | |
|---|---|---|
| `.Inset` | `bool` | Whether its words are indented, in line with rows that have an icon. |
| `.Disabled` | `bool` | Whether it is shown and can't be chosen. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### ContextMenuSubContent

shadcn's `ContextMenuSubContent`: the menu beside the row.

### ContextMenuCheckboxItem

shadcn's `ContextMenuCheckboxItem`: a row that is on or off. The menu stays open.

| Step | Takes | |
|---|---|---|
| `.Inset` | `bool` | Whether its words are indented, in line with rows that have an icon. |
| `.Checked` | `bool` | Whether it is on. |
| `.Bind` | `Expression<Func<bool>>` | The member that says whether it is on. |
| `.OnCheckedChange` | `Callback<bool>` | Runs with whether it is on, once that changed. |
| `.Disabled` | `bool` | Whether it is shown and can't be chosen. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### ContextMenuRadioGroup

shadcn's `ContextMenuRadioGroup`: rows of which one is chosen. The menu stays open.

| Step | Takes | |
|---|---|---|
| `.Value` | `string` | The chosen row's `Value`. |
| `.Bind` | `Expression<Func<string>>` | The member that holds the chosen row's `Value`. |
| `.OnValueChange` | `Callback<string>` | Runs with the chosen row's `Value`. |

### ContextMenuRadioItem

shadcn's `ContextMenuRadioItem`: one of the group's rows.

| Step | Takes | |
|---|---|---|
| `.Inset` | `bool` | Whether its words are indented, in line with rows that have an icon. |
| `.Value` | `string` | What the group's `Value` is when it is chosen. |
| `.Disabled` | `bool` | Whether it is shown and can't be chosen. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### ContextMenuSeparator

shadcn's `ContextMenuSeparator`: a `<div>`.

### ContextMenuShortcut

shadcn's `ContextMenuShortcut`: a `<span>`.
