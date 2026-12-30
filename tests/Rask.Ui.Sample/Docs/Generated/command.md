# Command

Command menu for search and quick actions.

<!-- example:command-demo -->

```csharp
Ui.Command.Class("max-w-sm rounded-lg border")[
    Ui.CommandInput.Placeholder("Type a command or search..."),
    Ui.CommandList[
        Ui.CommandEmpty["No results found."],
        Ui.CommandGroup.Heading("Suggestions")[
            Ui.CommandItem[
                Lucide.Calendar,
                Span["Calendar"]
            ],
            Ui.CommandItem[
                Lucide.Smile,
                Span["Search Emoji"]
            ],
            Ui.CommandItem.Disabled()[
                Lucide.Calculator,
                Span["Calculator"]
            ]
        ],
        Ui.CommandSeparator,
        Ui.CommandGroup.Heading("Settings")[
            Ui.CommandItem[
                Lucide.User,
                Span["Profile"],
                Ui.CommandShortcut["⌘P"]
            ],
            Ui.CommandItem[
                Lucide.CreditCard,
                Span["Billing"],
                Ui.CommandShortcut["⌘B"]
            ],
            Ui.CommandItem[
                Lucide.Settings,
                Span["Settings"],
                Ui.CommandShortcut["⌘S"]
            ]
        ]
    ]
]
```

## Usage

```csharp
Ui.Command.Class("max-w-sm rounded-lg border")[
    Ui.CommandInput.Placeholder("Type a command or search..."),
    Ui.CommandList[
        Ui.CommandEmpty["No results found."],
        Ui.CommandGroup.Heading("Suggestions")[
            Ui.CommandItem["Calendar"],
            Ui.CommandItem["Search Emoji"],
            Ui.CommandItem["Calculator"]
        ],
        Ui.CommandSeparator,
        Ui.CommandGroup.Heading("Settings")[
            Ui.CommandItem["Profile"],
            Ui.CommandItem["Billing"],
            Ui.CommandItem["Settings"]
        ]
    ]
]
```

All of that is the browser's; the page hears the command that is run: `Ui.CommandItem.OnClick(Open)["Calendar"]`.

## Composition

Use the following composition to build a `Command`:

```text
Command
├── CommandInput
└── CommandList
    ├── CommandEmpty
    ├── CommandGroup
    │   ├── CommandItem
    │   └── CommandItem
    ├── CommandSeparator
    └── CommandGroup
        ├── CommandItem
        └── CommandItem
```

## Basic

A simple command menu in a dialog.

<!-- example:command-basic -->

```csharp
private bool Open { get; set; }

protected override Component? Render() =>
    Div.Class("flex flex-col gap-4")[
        Ui.Button.Outline.OnClick(() => { Open = true; }).Class("w-fit")["Open Menu"],
        Ui.CommandDialog.Open(Open).OnOpenChange(open => { Open = open; })[
            Ui.Command[
                Ui.CommandInput.Placeholder("Type a command or search..."),
                Ui.CommandList[
                    Ui.CommandEmpty["No results found."],
                    Ui.CommandGroup.Heading("Suggestions")[
                        Ui.CommandItem["Calendar"],
                        Ui.CommandItem["Search Emoji"],
                        Ui.CommandItem["Calculator"]
                    ]
                ]
            ]
        ]
    ];
```

## Shortcuts

<!-- example:command-shortcuts -->

```csharp
private bool Open { get; set; }

protected override Component? Render() =>
    Div.Class("flex flex-col gap-4")[
        Ui.Button.Outline.OnClick(() => { Open = true; }).Class("w-fit")["Open Menu"],
        Ui.CommandDialog.Open(Open).OnOpenChange(open => { Open = open; })[
            Ui.Command[
                Ui.CommandInput.Placeholder("Type a command or search..."),
                Ui.CommandList[
                    Ui.CommandEmpty["No results found."],
                    Ui.CommandGroup.Heading("Settings")[
                        Ui.CommandItem[
                            Lucide.User,
                            Span["Profile"],
                            Ui.CommandShortcut["⌘P"]
                        ],
                        Ui.CommandItem[
                            Lucide.CreditCard,
                            Span["Billing"],
                            Ui.CommandShortcut["⌘B"]
                        ],
                        Ui.CommandItem[
                            Lucide.Settings,
                            Span["Settings"],
                            Ui.CommandShortcut["⌘S"]
                        ]
                    ]
                ]
            ]
        ]
    ];
```

## Groups

A command menu with groups, icons and separators.

<!-- example:command-groups -->

```csharp
private bool Open { get; set; }

protected override Component? Render() =>
    Div.Class("flex flex-col gap-4")[
        Ui.Button.Outline.OnClick(() => { Open = true; }).Class("w-fit")["Open Menu"],
        Ui.CommandDialog.Open(Open).OnOpenChange(open => { Open = open; })[
            Ui.Command[
                Ui.CommandInput.Placeholder("Type a command or search..."),
                Ui.CommandList[
                    Ui.CommandEmpty["No results found."],
                    Ui.CommandGroup.Heading("Suggestions")[
                        Ui.CommandItem[
                            Lucide.Calendar,
                            Span["Calendar"]
                        ],
                        Ui.CommandItem[
                            Lucide.Smile,
                            Span["Search Emoji"]
                        ],
                        Ui.CommandItem[
                            Lucide.Calculator,
                            Span["Calculator"]
                        ]
                    ],
                    Ui.CommandSeparator,
                    Ui.CommandGroup.Heading("Settings")[
                        Ui.CommandItem[
                            Lucide.User,
                            Span["Profile"],
                            Ui.CommandShortcut["⌘P"]
                        ],
                        Ui.CommandItem[
                            Lucide.CreditCard,
                            Span["Billing"],
                            Ui.CommandShortcut["⌘B"]
                        ],
                        Ui.CommandItem[
                            Lucide.Settings,
                            Span["Settings"],
                            Ui.CommandShortcut["⌘S"]
                        ]
                    ]
                ]
            ]
        ]
    ];
```

## Scrollable

Scrollable command menu with multiple items.

<!-- example:command-scrollable -->

```csharp
private bool Open { get; set; }

protected override Component? Render() =>
    Div.Class("flex flex-col gap-4")[
        Ui.Button.Outline.OnClick(() => { Open = true; }).Class("w-fit")["Open Menu"],
        Ui.CommandDialog.Open(Open).OnOpenChange(open => { Open = open; })[
            Ui.Command[
                Ui.CommandInput.Placeholder("Type a command or search..."),
                Ui.CommandList[
                    Ui.CommandEmpty["No results found."],
                    Ui.CommandGroup.Heading("Navigation")[
                        Ui.CommandItem[
                            Lucide.Home,
                            Span["Home"],
                            Ui.CommandShortcut["⌘H"]
                        ],
                        Ui.CommandItem[
                            Lucide.Inbox,
                            Span["Inbox"],
                            Ui.CommandShortcut["⌘I"]
                        ],
                        Ui.CommandItem[
                            Lucide.FileText,
                            Span["Documents"],
                            Ui.CommandShortcut["⌘D"]
                        ],
                        Ui.CommandItem[
                            Lucide.Folder,
                            Span["Folders"],
                            Ui.CommandShortcut["⌘F"]
                        ]
                    ],
                    Ui.CommandSeparator,
                    Ui.CommandGroup.Heading("Actions")[
                        Ui.CommandItem[
                            Lucide.Plus,
                            Span["New File"],
                            Ui.CommandShortcut["⌘N"]
                        ],
                        Ui.CommandItem[
                            Lucide.FolderPlus,
                            Span["New Folder"],
                            Ui.CommandShortcut["⇧⌘N"]
                        ],
                        Ui.CommandItem[
                            Lucide.Copy,
                            Span["Copy"],
                            Ui.CommandShortcut["⌘C"]
                        ],
                        Ui.CommandItem[
                            Lucide.Scissors,
                            Span["Cut"],
                            Ui.CommandShortcut["⌘X"]
                        ],
                        Ui.CommandItem[
                            Lucide.ClipboardPaste,
                            Span["Paste"],
                            Ui.CommandShortcut["⌘V"]
                        ],
                        Ui.CommandItem[
                            Lucide.Trash,
                            Span["Delete"],
                            Ui.CommandShortcut["⌫"]
                        ]
                    ],
                    Ui.CommandSeparator,
                    Ui.CommandGroup.Heading("View")[
                        Ui.CommandItem[
                            Lucide.LayoutGrid,
                            Span["Grid View"]
                        ],
                        Ui.CommandItem[
                            Lucide.List,
                            Span["List View"]
                        ],
                        Ui.CommandItem[
                            Lucide.ZoomIn,
                            Span["Zoom In"],
                            Ui.CommandShortcut["⌘+"]
                        ],
                        Ui.CommandItem[
                            Lucide.ZoomOut,
                            Span["Zoom Out"],
                            Ui.CommandShortcut["⌘-"]
                        ]
                    ],
                    Ui.CommandSeparator,
                    Ui.CommandGroup.Heading("Account")[
                        Ui.CommandItem[
                            Lucide.User,
                            Span["Profile"],
                            Ui.CommandShortcut["⌘P"]
                        ],
                        Ui.CommandItem[
                            Lucide.CreditCard,
                            Span["Billing"],
                            Ui.CommandShortcut["⌘B"]
                        ],
                        Ui.CommandItem[
                            Lucide.Settings,
                            Span["Settings"],
                            Ui.CommandShortcut["⌘S"]
                        ],
                        Ui.CommandItem[
                            Lucide.Bell,
                            Span["Notifications"]
                        ],
                        Ui.CommandItem[
                            Lucide.HelpCircle,
                            Span["Help & Support"]
                        ]
                    ],
                    Ui.CommandSeparator,
                    Ui.CommandGroup.Heading("Tools")[
                        Ui.CommandItem[
                            Lucide.Calculator,
                            Span["Calculator"]
                        ],
                        Ui.CommandItem[
                            Lucide.Calendar,
                            Span["Calendar"]
                        ],
                        Ui.CommandItem[
                            Lucide.Image,
                            Span["Image Editor"]
                        ],
                        Ui.CommandItem[
                            Lucide.Code,
                            Span["Code Editor"]
                        ]
                    ]
                ]
            ]
        ]
    ];
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Command

shadcn's `Command`: a search box over a list of commands. Typing narrows it, the arrows walk it, Enter runs the one that is lit.

### CommandDialog

shadcn's `CommandDialog`: a `Command` in a dialog, open for as long as the page says so.

| Step | Takes | |
|---|---|---|
| `.Open` | `bool` | Whether it is open, where the page decides it. |
| `.OnClose` | `Callback` | Runs when it has closed: Escape, the cross, a press outside, a `Close` part. |
| `.OnOpenChange` | `Callback<bool>` | Runs as the reader opens and shuts it. With a trigger inside and `Open`, this is how the page knows it is open. |
| `.Title` | `string` | Its name for a screen reader; nothing is drawn. `Command Palette` when unset. |
| `.Description` | `string` | What it is for, for a screen reader. `Search for a command to run...` when unset. |
| `.ShowCloseButton` | `bool` | Whether it has a button that closes it. `false` when unset. |

### CommandInput

shadcn's `CommandInput`: what narrows the list. In a dialog it has the focus as it opens.

| Step | Takes | |
|---|---|---|
| `.Placeholder` | `string` | Shown while it is empty. |
| `.Disabled` | `bool` | Whether it takes no input. |
| `.OnValueChange` | `Callback<string>` | Runs with what is typed, for a list the page searches by itself. |

### CommandList

shadcn's `CommandList`: the commands, which scroll.

### CommandEmpty

shadcn's `CommandEmpty`: said while nothing matches what is typed.

### CommandGroup

shadcn's `CommandGroup`: commands under a heading. It goes while none of them matches.

| Step | Takes | |
|---|---|---|
| `.Heading` | `string` | The words over it. |

### CommandSeparator

shadcn's `CommandSeparator`: a `<div>`.

### CommandItem

shadcn's `CommandItem`: one command, found by its words.

| Step | Takes | |
|---|---|---|
| `.Value` | `string` | The words it is found by, where they are not the ones it shows. |
| `.Keywords` | `string` | Other words it is found by. |
| `.Disabled` | `bool` | Whether it is shown and can't be run. |
| `.Checked` | `bool` | Whether it is ticked. |
| `.OnClick` | `Callback` | Runs as it is pressed, or as Enter is while it is lit. |

### CommandShortcut

shadcn's `CommandShortcut`: a `<span>`.
