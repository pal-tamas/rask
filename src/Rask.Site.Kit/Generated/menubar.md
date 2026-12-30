# Menubar

A visually persistent menu common in desktop applications that provides quick access to a consistent set of commands.

<!-- example:menubar-demo -->

```csharp
Ui.Menubar.Class("w-72")[
    Ui.MenubarMenu[
        Ui.MenubarTrigger["File"],
        Ui.MenubarContent[
            Ui.MenubarGroup[
                Ui.MenubarItem[
                    "New Tab ",
                    Ui.MenubarShortcut["⌘T"]
                ],
                Ui.MenubarItem[
                    "New Window ",
                    Ui.MenubarShortcut["⌘N"]
                ],
                Ui.MenubarItem.Disabled()["New Incognito Window"]
            ],
            Ui.MenubarSeparator,
            Ui.MenubarGroup[
                Ui.MenubarSub[
                    Ui.MenubarSubTrigger["Share"],
                    Ui.MenubarSubContent[
                        Ui.MenubarGroup[
                            Ui.MenubarItem["Email link"],
                            Ui.MenubarItem["Messages"],
                            Ui.MenubarItem["Notes"]
                        ]
                    ]
                ]
            ],
            Ui.MenubarSeparator,
            Ui.MenubarGroup[
                Ui.MenubarItem[
                    "Print... ",
                    Ui.MenubarShortcut["⌘P"]
                ]
            ]
        ]
    ],
    Ui.MenubarMenu[
        Ui.MenubarTrigger["Edit"],
        Ui.MenubarContent[
            Ui.MenubarGroup[
                Ui.MenubarItem[
                    "Undo ",
                    Ui.MenubarShortcut["⌘Z"]
                ],
                Ui.MenubarItem[
                    "Redo ",
                    Ui.MenubarShortcut["⇧⌘Z"]
                ]
            ],
            Ui.MenubarSeparator,
            Ui.MenubarGroup[
                Ui.MenubarSub[
                    Ui.MenubarSubTrigger["Find"],
                    Ui.MenubarSubContent[
                        Ui.MenubarGroup[
                            Ui.MenubarItem["Search the web"]
                        ],
                        Ui.MenubarSeparator,
                        Ui.MenubarGroup[
                            Ui.MenubarItem["Find..."],
                            Ui.MenubarItem["Find Next"],
                            Ui.MenubarItem["Find Previous"]
                        ]
                    ]
                ]
            ],
            Ui.MenubarSeparator,
            Ui.MenubarGroup[
                Ui.MenubarItem["Cut"],
                Ui.MenubarItem["Copy"],
                Ui.MenubarItem["Paste"]
            ]
        ]
    ],
    Ui.MenubarMenu[
        Ui.MenubarTrigger["View"],
        Ui.MenubarContent.Class("w-44")[
            Ui.MenubarGroup[
                Ui.MenubarCheckboxItem["Bookmarks Bar"],
                Ui.MenubarCheckboxItem.Checked()["Full URLs"]
            ],
            Ui.MenubarSeparator,
            Ui.MenubarGroup[
                Ui.MenubarItem.Inset()[
                    "Reload ",
                    Ui.MenubarShortcut["⌘R"]
                ],
                Ui.MenubarItem.Disabled().Inset()[
                    "Force Reload ",
                    Ui.MenubarShortcut["⇧⌘R"]
                ]
            ],
            Ui.MenubarSeparator,
            Ui.MenubarGroup[
                Ui.MenubarItem.Inset()["Toggle Fullscreen"]
            ],
            Ui.MenubarSeparator,
            Ui.MenubarGroup[
                Ui.MenubarItem.Inset()["Hide Sidebar"]
            ]
        ]
    ],
    Ui.MenubarMenu[
        Ui.MenubarTrigger["Profiles"],
        Ui.MenubarContent[
            Ui.MenubarRadioGroup.Value("benoit")[
                Ui.MenubarRadioItem.Value("andy")["Andy"],
                Ui.MenubarRadioItem.Value("benoit")["Benoit"],
                Ui.MenubarRadioItem.Value("Luis")["Luis"]
            ],
            Ui.MenubarSeparator,
            Ui.MenubarGroup[
                Ui.MenubarItem.Inset()["Edit..."]
            ],
            Ui.MenubarSeparator,
            Ui.MenubarGroup[
                Ui.MenubarItem.Inset()["Add Profile..."]
            ]
        ]
    ]
]
```

## Usage

```csharp
Ui.Menubar[
    Ui.MenubarMenu[
        Ui.MenubarTrigger["File"],
        Ui.MenubarContent[
            Ui.MenubarGroup[
                Ui.MenubarItem[
                    "New Tab ",
                    Ui.MenubarShortcut["⌘T"]
                ],
                Ui.MenubarItem["New Window"]
            ],
            Ui.MenubarSeparator,
            Ui.MenubarGroup[
                Ui.MenubarItem["Share"],
                Ui.MenubarItem["Print"]
            ]
        ]
    ]
]
```

## Composition

Use the following composition to build a `Menubar`:

```text
Menubar
├── MenubarMenu
│   ├── MenubarTrigger
│   └── MenubarContent
│       ├── MenubarGroup
│       │   ├── MenubarLabel
│       │   ├── MenubarItem
│       │   └── MenubarItem
│       ├── MenubarSeparator
│       ├── MenubarGroup
│       │   ├── MenubarLabel
│       │   ├── MenubarCheckboxItem
│       │   └── MenubarCheckboxItem
│       ├── MenubarSeparator
│       ├── MenubarGroup
│       │   ├── MenubarLabel
│       │   └── MenubarRadioGroup
│       │       ├── MenubarRadioItem
│       │       └── MenubarRadioItem
│       └── MenubarSub
│           ├── MenubarSubTrigger
│           └── MenubarSubContent
│               └── MenubarGroup
│                   ├── MenubarLabel
│                   ├── MenubarItem
│                   └── MenubarItem
└── MenubarMenu
    ├── MenubarTrigger
    └── MenubarContent
        └── MenubarGroup
            ├── MenubarLabel
            ├── MenubarItem
            └── MenubarItem
```

## Checkbox

Use `MenubarCheckboxItem` for toggleable options.

<!-- example:menubar-checkbox -->

```csharp
Ui.Menubar.Class("w-72")[
    Ui.MenubarMenu[
        Ui.MenubarTrigger["View"],
        Ui.MenubarContent.Class("w-64")[
            Ui.MenubarCheckboxItem["Always Show Bookmarks Bar"],
            Ui.MenubarCheckboxItem.Checked()["Always Show Full URLs"],
            Ui.MenubarSeparator,
            Ui.MenubarItem.Inset()[
                "Reload ",
                Ui.MenubarShortcut["⌘R"]
            ],
            Ui.MenubarItem.Disabled().Inset()[
                "Force Reload ",
                Ui.MenubarShortcut["⇧⌘R"]
            ]
        ]
    ],
    Ui.MenubarMenu[
        Ui.MenubarTrigger["Format"],
        Ui.MenubarContent[
            Ui.MenubarCheckboxItem.Checked()["Strikethrough"],
            Ui.MenubarCheckboxItem["Code"],
            Ui.MenubarCheckboxItem["Superscript"]
        ]
    ]
]
```

## Radio

Use `MenubarRadioGroup` and `MenubarRadioItem` for single-select options.

<!-- example:menubar-radio -->

```csharp
private string User { get; set; } = "benoit";
private string Theme { get; set; } = "system";

protected override Component? Render() =>
    Ui.Menubar.Class("w-72")[
        Ui.MenubarMenu[
            Ui.MenubarTrigger["Profiles"],
            Ui.MenubarContent[
                Ui.MenubarRadioGroup.Bind(() => User)[
                    Ui.MenubarRadioItem.Value("andy")["Andy"],
                    Ui.MenubarRadioItem.Value("benoit")["Benoit"],
                    Ui.MenubarRadioItem.Value("luis")["Luis"]
                ],
                Ui.MenubarSeparator,
                Ui.MenubarItem.Inset()["Edit..."],
                Ui.MenubarItem.Inset()["Add Profile..."]
            ]
        ],
        Ui.MenubarMenu[
            Ui.MenubarTrigger["Theme"],
            Ui.MenubarContent[
                Ui.MenubarRadioGroup.Bind(() => Theme)[
                    Ui.MenubarRadioItem.Value("light")["Light"],
                    Ui.MenubarRadioItem.Value("dark")["Dark"],
                    Ui.MenubarRadioItem.Value("system")["System"]
                ]
            ]
        ]
    ];
```

## Submenu

Use `MenubarSub`, `MenubarSubTrigger`, and `MenubarSubContent` for nested menus.

<!-- example:menubar-submenu -->

```csharp
Ui.Menubar.Class("w-72")[
    Ui.MenubarMenu[
        Ui.MenubarTrigger["File"],
        Ui.MenubarContent[
            Ui.MenubarSub[
                Ui.MenubarSubTrigger["Share"],
                Ui.MenubarSubContent[
                    Ui.MenubarItem["Email link"],
                    Ui.MenubarItem["Messages"],
                    Ui.MenubarItem["Notes"]
                ]
            ],
            Ui.MenubarSeparator,
            Ui.MenubarItem[
                "Print... ",
                Ui.MenubarShortcut["⌘P"]
            ]
        ]
    ],
    Ui.MenubarMenu[
        Ui.MenubarTrigger["Edit"],
        Ui.MenubarContent[
            Ui.MenubarItem[
                "Undo ",
                Ui.MenubarShortcut["⌘Z"]
            ],
            Ui.MenubarItem[
                "Redo ",
                Ui.MenubarShortcut["⇧⌘Z"]
            ],
            Ui.MenubarSeparator,
            Ui.MenubarSub[
                Ui.MenubarSubTrigger["Find"],
                Ui.MenubarSubContent[
                    Ui.MenubarItem["Find..."],
                    Ui.MenubarItem["Find Next"],
                    Ui.MenubarItem["Find Previous"]
                ]
            ],
            Ui.MenubarSeparator,
            Ui.MenubarItem["Cut"],
            Ui.MenubarItem["Copy"],
            Ui.MenubarItem["Paste"]
        ]
    ]
]
```

## With Icons

<!-- example:menubar-icons -->

```csharp
Ui.Menubar.Class("w-72")[
    Ui.MenubarMenu[
        Ui.MenubarTrigger["File"],
        Ui.MenubarContent[
            Ui.MenubarItem[
                Lucide.File,
                "New File ",
                Ui.MenubarShortcut["⌘N"]
            ],
            Ui.MenubarItem[Lucide.Folder, "Open Folder"],
            Ui.MenubarSeparator,
            Ui.MenubarItem[
                Lucide.Save,
                "Save ",
                Ui.MenubarShortcut["⌘S"]
            ]
        ]
    ],
    Ui.MenubarMenu[
        Ui.MenubarTrigger["More"],
        Ui.MenubarContent[
            Ui.MenubarGroup[
                Ui.MenubarItem[Lucide.Settings, "Settings"],
                Ui.MenubarItem[Lucide.HelpCircle, "Help"],
                Ui.MenubarSeparator,
                Ui.MenubarItem.Destructive[Lucide.Trash, "Delete"]
            ]
        ]
    ]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Menubar

shadcn's `Menubar`.

### MenubarMenu

shadcn's `MenubarMenu`: one word of the bar and the menu under it.

### MenubarGroup

shadcn's `MenubarGroup`: a `<div>`.

### MenubarTrigger

shadcn's `MenubarTrigger`: the word that opens a menu.

| Step | Takes | |
|---|---|---|
| `.Disabled` | `bool` | Whether its menu can't be opened. |

### MenubarContent

shadcn's `MenubarContent`: the menu under its word.

| Step | Takes | |
|---|---|---|
| `.Align` | `.Start` `.Center` `.End` | Which edge of what opened it that it lines up with. `start` when unset. |
| `.AlignOffset` | `int` | How many pixels it is moved along what opened it. `-4` when unset. |
| `.Side` | `.Top` `.Right` `.Bottom` `.Left` | The side of what opened it that it opens on. `bottom` when unset. |
| `.SideOffset` | `int` | How many pixels it keeps from what opened it. `8` when unset. |

### MenubarItem

shadcn's `MenubarItem`: a row that runs something, or, with an `Href`, goes somewhere. The runtime's arrows, letters and Enter reach it.

| Step | Takes | |
|---|---|---|
| `.Inset` | `bool` | Whether its words are indented, in line with rows that have an icon. |
| `.Variant` | `.Destructive` | How it is drawn: `.Destructive` for what can't be undone. `default` when unset. |
| `.Disabled` | `bool` | Whether it is shown and can't be chosen. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### MenubarCheckboxItem

shadcn's `MenubarCheckboxItem`: a row that is on or off. The menu stays open.

| Step | Takes | |
|---|---|---|
| `.Inset` | `bool` | Whether its words are indented, in line with rows that have an icon. |
| `.Checked` | `bool` | Whether it is on. |
| `.Bind` | `Expression<Func<bool>>` | The member that says whether it is on. |
| `.OnCheckedChange` | `Callback<bool>` | Runs with whether it is on, once that changed. |
| `.Disabled` | `bool` | Whether it is shown and can't be chosen. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### MenubarRadioGroup

shadcn's `MenubarRadioGroup`: rows of which one is chosen. The menu stays open.

| Step | Takes | |
|---|---|---|
| `.Value` | `string` | The chosen row's `Value`. |
| `.Bind` | `Expression<Func<string>>` | The member that holds the chosen row's `Value`. |
| `.OnValueChange` | `Callback<string>` | Runs with the chosen row's `Value`. |

### MenubarRadioItem

shadcn's `MenubarRadioItem`: one of the group's rows.

| Step | Takes | |
|---|---|---|
| `.Inset` | `bool` | Whether its words are indented, in line with rows that have an icon. |
| `.Value` | `string` | What the group's `Value` is when it is chosen. |
| `.Disabled` | `bool` | Whether it is shown and can't be chosen. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### MenubarLabel

shadcn's `MenubarLabel`: a `<div>`.

| Step | Takes | |
|---|---|---|
| `.Inset` | `bool` | Whether it is indented, in line with rows that have an icon. |

### MenubarSeparator

shadcn's `MenubarSeparator`: a `<div>`.

### MenubarShortcut

shadcn's `MenubarShortcut`: a `<span>`.

### MenubarSub

shadcn's `MenubarSub`: a row and the menu that opens beside it.

### MenubarSubTrigger

shadcn's `MenubarSubTrigger`: the row that opens a menu beside it.

| Step | Takes | |
|---|---|---|
| `.Inset` | `bool` | Whether its words are indented, in line with rows that have an icon. |
| `.Disabled` | `bool` | Whether it is shown and can't be chosen. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### MenubarSubContent

shadcn's `MenubarSubContent`: the menu beside the row.
