# Dropdown Menu

Displays a menu to the user — such as a set of actions or functions — triggered by a button.

<!-- example:dropdown-menu-demo -->

```csharp
Ui.DropdownMenu[
    Ui.DropdownMenuTrigger[Ui.Button.Outline["Open"]],
    Ui.DropdownMenuContent.Class("w-40").Align(Ui.Align.Start)[
        Ui.DropdownMenuGroup[
            Ui.DropdownMenuLabel["My Account"],
            Ui.DropdownMenuItem[
                "Profile",
                Ui.DropdownMenuShortcut["⇧⌘P"]
            ],
            Ui.DropdownMenuItem[
                "Billing",
                Ui.DropdownMenuShortcut["⌘B"]
            ],
            Ui.DropdownMenuItem[
                "Settings",
                Ui.DropdownMenuShortcut["⌘S"]
            ]
        ],
        Ui.DropdownMenuSeparator,
        Ui.DropdownMenuGroup[
            Ui.DropdownMenuItem["Team"],
            Ui.DropdownMenuSub[
                Ui.DropdownMenuSubTrigger["Invite users"],
                Ui.DropdownMenuSubContent[
                    Ui.DropdownMenuItem["Email"],
                    Ui.DropdownMenuItem["Message"],
                    Ui.DropdownMenuSeparator,
                    Ui.DropdownMenuItem["More..."]
                ]
            ],
            Ui.DropdownMenuItem[
                "New Team",
                Ui.DropdownMenuShortcut["⌘+T"]
            ]
        ],
        Ui.DropdownMenuSeparator,
        Ui.DropdownMenuGroup[
            Ui.DropdownMenuItem["GitHub"],
            Ui.DropdownMenuItem["Support"],
            Ui.DropdownMenuItem.Disabled()["API"]
        ],
        Ui.DropdownMenuSeparator,
        Ui.DropdownMenuGroup[
            Ui.DropdownMenuItem[
                "Log out",
                Ui.DropdownMenuShortcut["⇧⌘Q"]
            ]
        ]
    ]
]
```

## Usage

```csharp
Ui.DropdownMenu[
    Ui.DropdownMenuTrigger[Ui.Button.Outline["Open"]],
    Ui.DropdownMenuContent[
        Ui.DropdownMenuGroup[
            Ui.DropdownMenuLabel["My Account"],
            Ui.DropdownMenuItem["Profile"],
            Ui.DropdownMenuItem["Billing"]
        ],
        Ui.DropdownMenuSeparator,
        Ui.DropdownMenuGroup[
            Ui.DropdownMenuItem["Team"],
            Ui.DropdownMenuItem["Subscription"]
        ]
    ]
]
```

## Composition

Use the following composition to build a `DropdownMenu`:

```text
DropdownMenu
├── DropdownMenuTrigger
└── DropdownMenuContent
    ├── DropdownMenuGroup
    │   ├── DropdownMenuLabel
    │   ├── DropdownMenuItem
    │   └── DropdownMenuItem
    ├── DropdownMenuSeparator
    ├── DropdownMenuGroup
    │   ├── DropdownMenuLabel
    │   ├── DropdownMenuCheckboxItem
    │   └── DropdownMenuCheckboxItem
    ├── DropdownMenuSeparator
    ├── DropdownMenuGroup
    │   ├── DropdownMenuLabel
    │   └── DropdownMenuRadioGroup
    │       ├── DropdownMenuRadioItem
    │       └── DropdownMenuRadioItem
    └── DropdownMenuSub
        ├── DropdownMenuSubTrigger
        └── DropdownMenuSubContent
            └── DropdownMenuGroup
                ├── DropdownMenuLabel
                ├── DropdownMenuItem
                └── DropdownMenuItem
```

## Basic

A basic dropdown menu with labels and separators.

<!-- example:dropdown-menu-basic -->

```csharp
Ui.DropdownMenu[
    Ui.DropdownMenuTrigger[Ui.Button.Outline["Open"]],
    Ui.DropdownMenuContent[
        Ui.DropdownMenuGroup[
            Ui.DropdownMenuLabel["My Account"],
            Ui.DropdownMenuItem["Profile"],
            Ui.DropdownMenuItem["Billing"],
            Ui.DropdownMenuItem["Settings"]
        ],
        Ui.DropdownMenuSeparator,
        Ui.DropdownMenuItem["GitHub"],
        Ui.DropdownMenuItem["Support"],
        Ui.DropdownMenuItem.Disabled()["API"]
    ]
]
```

## Submenu

Use `DropdownMenuSub` to nest secondary actions.

<!-- example:dropdown-menu-submenu -->

```csharp
Ui.DropdownMenu[
    Ui.DropdownMenuTrigger[Ui.Button.Outline["Open"]],
    Ui.DropdownMenuContent[
        Ui.DropdownMenuGroup[
            Ui.DropdownMenuItem["Team"],
            Ui.DropdownMenuSub[
                Ui.DropdownMenuSubTrigger["Invite users"],
                Ui.DropdownMenuSubContent[
                    Ui.DropdownMenuItem["Email"],
                    Ui.DropdownMenuItem["Message"],
                    Ui.DropdownMenuSub[
                        Ui.DropdownMenuSubTrigger["More options"],
                        Ui.DropdownMenuSubContent[
                            Ui.DropdownMenuItem["Calendly"],
                            Ui.DropdownMenuItem["Slack"],
                            Ui.DropdownMenuSeparator,
                            Ui.DropdownMenuItem["Webhook"]
                        ]
                    ],
                    Ui.DropdownMenuSeparator,
                    Ui.DropdownMenuItem["Advanced..."]
                ]
            ],
            Ui.DropdownMenuItem[
                "New Team",
                Ui.DropdownMenuShortcut["⌘+T"]
            ]
        ]
    ]
]
```

## Shortcuts

Add `DropdownMenuShortcut` to show keyboard hints.

<!-- example:dropdown-menu-shortcuts -->

```csharp
Ui.DropdownMenu[
    Ui.DropdownMenuTrigger[Ui.Button.Outline["Open"]],
    Ui.DropdownMenuContent[
        Ui.DropdownMenuGroup[
            Ui.DropdownMenuLabel["My Account"],
            Ui.DropdownMenuItem[
                "Profile",
                Ui.DropdownMenuShortcut["⇧⌘P"]
            ],
            Ui.DropdownMenuItem[
                "Billing",
                Ui.DropdownMenuShortcut["⌘B"]
            ],
            Ui.DropdownMenuItem[
                "Settings",
                Ui.DropdownMenuShortcut["⌘S"]
            ]
        ],
        Ui.DropdownMenuSeparator,
        Ui.DropdownMenuItem[
            "Log out",
            Ui.DropdownMenuShortcut["⇧⌘Q"]
        ]
    ]
]
```

## Icons

Combine icons with labels for quick scanning.

<!-- example:dropdown-menu-icons -->

```csharp
Ui.DropdownMenu[
    Ui.DropdownMenuTrigger[Ui.Button.Outline["Open"]],
    Ui.DropdownMenuContent[
        Ui.DropdownMenuItem[Lucide.User, "Profile"],
        Ui.DropdownMenuItem[Lucide.CreditCard, "Billing"],
        Ui.DropdownMenuItem[Lucide.Settings, "Settings"],
        Ui.DropdownMenuSeparator,
        Ui.DropdownMenuItem.Destructive[Lucide.LogOut, "Log out"]
    ]
]
```

## Checkboxes

Use `DropdownMenuCheckboxItem` for toggles.

<!-- example:dropdown-menu-checkboxes -->

```csharp
private bool ShowStatusBar { get; set; } = true;
private bool ShowActivityBar { get; set; }
private bool ShowPanel { get; set; }

protected override Component? Render() =>
    Ui.DropdownMenu[
        Ui.DropdownMenuTrigger[Ui.Button.Outline["Open"]],
        Ui.DropdownMenuContent.Class("w-40")[
            Ui.DropdownMenuGroup[
                Ui.DropdownMenuLabel["Appearance"],
                Ui.DropdownMenuCheckboxItem.Bind(() => ShowStatusBar)["Status Bar"],
                Ui.DropdownMenuCheckboxItem.Bind(() => ShowActivityBar).Disabled()["Activity Bar"],
                Ui.DropdownMenuCheckboxItem.Bind(() => ShowPanel)["Panel"]
            ]
        ]
    ];
```

## Checkboxes Icons

Add icons to checkbox items.

<!-- example:dropdown-menu-checkboxes-icons -->

```csharp
private bool NotificationsEmail { get; set; } = true;
private bool NotificationsSms { get; set; }
private bool NotificationsPush { get; set; } = true;

protected override Component? Render() =>
    Ui.DropdownMenu[
        Ui.DropdownMenuTrigger[Ui.Button.Outline["Notifications"]],
        Ui.DropdownMenuContent.Class("w-48")[
            Ui.DropdownMenuGroup[
                Ui.DropdownMenuLabel["Notification Preferences"],
                Ui.DropdownMenuCheckboxItem.Bind(() => NotificationsEmail)[Lucide.Mail, "Email notifications"],
                Ui.DropdownMenuCheckboxItem.Bind(() => NotificationsSms)[Lucide.MessageSquare, "SMS notifications"],
                Ui.DropdownMenuCheckboxItem.Bind(() => NotificationsPush)[Lucide.Bell, "Push notifications"]
            ]
        ]
    ];
```

## Radio Group

Use `DropdownMenuRadioGroup` for exclusive choices.

<!-- example:dropdown-menu-radio-group -->

```csharp
private string Position { get; set; } = "bottom";

protected override Component? Render() =>
    Ui.DropdownMenu[
        Ui.DropdownMenuTrigger[Ui.Button.Outline["Open"]],
        Ui.DropdownMenuContent.Class("w-32")[
            Ui.DropdownMenuGroup[
                Ui.DropdownMenuLabel["Panel Position"],
                Ui.DropdownMenuRadioGroup.Bind(() => Position)[
                    Ui.DropdownMenuRadioItem.Value("top")["Top"],
                    Ui.DropdownMenuRadioItem.Value("bottom")["Bottom"],
                    Ui.DropdownMenuRadioItem.Value("right")["Right"]
                ]
            ]
        ]
    ];
```

## Radio Icons

Show radio options with icons.

<!-- example:dropdown-menu-radio-icons -->

```csharp
private string PaymentMethod { get; set; } = "card";

protected override Component? Render() =>
    Ui.DropdownMenu[
        Ui.DropdownMenuTrigger[Ui.Button.Outline["Payment Method"]],
        Ui.DropdownMenuContent.Class("min-w-56")[
            Ui.DropdownMenuGroup[
                Ui.DropdownMenuLabel["Select Payment Method"],
                Ui.DropdownMenuRadioGroup.Bind(() => PaymentMethod)[
                    Ui.DropdownMenuRadioItem.Value("card")[Lucide.CreditCard, "Credit Card"],
                    Ui.DropdownMenuRadioItem.Value("paypal")[Lucide.Wallet, "PayPal"],
                    Ui.DropdownMenuRadioItem.Value("bank")[Lucide.Building2, "Bank Transfer"]
                ]
            ]
        ]
    ];
```

## Destructive

Use `.Destructive` for irreversible actions.

<!-- example:dropdown-menu-destructive -->

```csharp
Ui.DropdownMenu[
    Ui.DropdownMenuTrigger[Ui.Button.Outline["Actions"]],
    Ui.DropdownMenuContent[
        Ui.DropdownMenuGroup[
            Ui.DropdownMenuItem[Lucide.Pencil, "Edit"],
            Ui.DropdownMenuItem[Lucide.Share, "Share"]
        ],
        Ui.DropdownMenuSeparator,
        Ui.DropdownMenuGroup[
            Ui.DropdownMenuItem.Destructive[Lucide.Trash, "Delete"]
        ]
    ]
]
```

## Avatar

An account switcher dropdown triggered by an avatar.

<!-- example:dropdown-menu-avatar -->

```csharp
Ui.DropdownMenu[
    Ui.DropdownMenuTrigger[
        Ui.Button.Ghost.Icon.Class("rounded-full")[
            Ui.Avatar[
                Ui.AvatarImage.Src("/img/person.svg").Alt("shadcn"),
                Ui.AvatarFallback["LR"]
            ]
        ]
    ],
    Ui.DropdownMenuContent.Align(Ui.Align.End)[
        Ui.DropdownMenuGroup[
            Ui.DropdownMenuItem[Lucide.BadgeCheck, "Account"],
            Ui.DropdownMenuItem[Lucide.CreditCard, "Billing"],
            Ui.DropdownMenuItem[Lucide.Bell, "Notifications"]
        ],
        Ui.DropdownMenuSeparator,
        Ui.DropdownMenuItem[Lucide.LogOut, "Sign Out"]
    ]
]
```

## Complex

A richer example combining groups, icons, and submenus.

<!-- example:dropdown-menu-complex -->

```csharp
private bool NotificationsEmail { get; set; } = true;
private bool NotificationsSms { get; set; }
private bool NotificationsPush { get; set; } = true;
private string Theme { get; set; } = "light";

protected override Component? Render() =>
    Ui.DropdownMenu[
        Ui.DropdownMenuTrigger[Ui.Button.Outline["Complex Menu"]],
        Ui.DropdownMenuContent.Class("w-44")[
            Ui.DropdownMenuGroup[
                Ui.DropdownMenuLabel["File"],
                Ui.DropdownMenuItem[
                    Lucide.File,
                    "New File",
                    Ui.DropdownMenuShortcut["⌘N"]
                ],
                Ui.DropdownMenuItem[
                    Lucide.Folder,
                    "New Folder",
                    Ui.DropdownMenuShortcut["⇧⌘N"]
                ],
                Ui.DropdownMenuSub[
                    Ui.DropdownMenuSubTrigger[Lucide.FolderOpen, "Open Recent"],
                    Ui.DropdownMenuSubContent[
                        Ui.DropdownMenuGroup[
                            Ui.DropdownMenuLabel["Recent Projects"],
                            Ui.DropdownMenuItem[Lucide.FileCode, "Project Alpha"],
                            Ui.DropdownMenuItem[Lucide.FileCode, "Project Beta"],
                            Ui.DropdownMenuSub[
                                Ui.DropdownMenuSubTrigger[Lucide.Ellipsis, "More Projects"],
                                Ui.DropdownMenuSubContent[
                                    Ui.DropdownMenuItem[Lucide.FileCode, "Project Gamma"],
                                    Ui.DropdownMenuItem[Lucide.FileCode, "Project Delta"]
                                ]
                            ]
                        ],
                        Ui.DropdownMenuSeparator,
                        Ui.DropdownMenuGroup[
                            Ui.DropdownMenuItem[Lucide.FolderSearch, "Browse..."]
                        ]
                    ]
                ],
                Ui.DropdownMenuSeparator,
                Ui.DropdownMenuItem[
                    Lucide.Save,
                    "Save",
                    Ui.DropdownMenuShortcut["⌘S"]
                ],
                Ui.DropdownMenuItem[
                    Lucide.Download,
                    "Export",
                    Ui.DropdownMenuShortcut["⇧⌘E"]
                ]
            ],
            Ui.DropdownMenuSeparator,
            Ui.DropdownMenuGroup[
                Ui.DropdownMenuLabel["View"],
                Ui.DropdownMenuCheckboxItem.Bind(() => NotificationsEmail)[Lucide.Eye, "Show Sidebar"],
                Ui.DropdownMenuCheckboxItem.Bind(() => NotificationsSms)[Lucide.Layout, "Show Status Bar"],
                Ui.DropdownMenuSub[
                    Ui.DropdownMenuSubTrigger[Lucide.Palette, "Theme"],
                    Ui.DropdownMenuSubContent[
                        Ui.DropdownMenuGroup[
                            Ui.DropdownMenuLabel["Appearance"],
                            Ui.DropdownMenuRadioGroup.Bind(() => Theme)[
                                Ui.DropdownMenuRadioItem.Value("light")[Lucide.Sun, "Light"],
                                Ui.DropdownMenuRadioItem.Value("dark")[Lucide.Moon, "Dark"],
                                Ui.DropdownMenuRadioItem.Value("system")[Lucide.Monitor, "System"]
                            ]
                        ]
                    ]
                ]
            ],
            Ui.DropdownMenuSeparator,
            Ui.DropdownMenuGroup[
                Ui.DropdownMenuLabel["Account"],
                Ui.DropdownMenuItem[
                    Lucide.User,
                    "Profile",
                    Ui.DropdownMenuShortcut["⇧⌘P"]
                ],
                Ui.DropdownMenuItem[Lucide.CreditCard, "Billing"],
                Ui.DropdownMenuSub[
                    Ui.DropdownMenuSubTrigger[Lucide.Settings, "Settings"],
                    Ui.DropdownMenuSubContent[
                        Ui.DropdownMenuGroup[
                            Ui.DropdownMenuLabel["Preferences"],
                            Ui.DropdownMenuItem[Lucide.Keyboard, "Keyboard Shortcuts"],
                            Ui.DropdownMenuItem[Lucide.Languages, "Language"],
                            Ui.DropdownMenuSub[
                                Ui.DropdownMenuSubTrigger[Lucide.Bell, "Notifications"],
                                Ui.DropdownMenuSubContent[
                                    Ui.DropdownMenuGroup[
                                        Ui.DropdownMenuLabel["Notification Types"],
                                        Ui.DropdownMenuCheckboxItem.Bind(() => NotificationsPush)[Lucide.Bell, "Push Notifications"],
                                        Ui.DropdownMenuCheckboxItem.Bind(() => NotificationsEmail)[Lucide.Mail, "Email Notifications"]
                                    ]
                                ]
                            ]
                        ],
                        Ui.DropdownMenuSeparator,
                        Ui.DropdownMenuGroup[
                            Ui.DropdownMenuItem[Lucide.Shield, "Privacy & Security"]
                        ]
                    ]
                ]
            ],
            Ui.DropdownMenuSeparator,
            Ui.DropdownMenuGroup[
                Ui.DropdownMenuItem[Lucide.HelpCircle, "Help & Support"],
                Ui.DropdownMenuItem[Lucide.FileText, "Documentation"]
            ],
            Ui.DropdownMenuSeparator,
            Ui.DropdownMenuGroup[
                Ui.DropdownMenuItem.Destructive[
                    Lucide.LogOut,
                    "Sign Out",
                    Ui.DropdownMenuShortcut["⇧⌘Q"]
                ]
            ]
        ]
    ];
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### DropdownMenu

shadcn's `DropdownMenu`: a button and the menu under it.

### DropdownMenuTrigger

shadcn's `DropdownMenuTrigger`: what opens it: the button written inside, or a plain one around its words.

### DropdownMenuContent

shadcn's `DropdownMenuContent`: the menu, whatever opens it. The arrows, letters and Escape are the runtime's.

| Step | Takes | |
|---|---|---|
| `.Align` | `.Start` `.Center` `.End` | Which edge of what opened it that it lines up with. `start` when unset. |
| `.AlignOffset` | `int` | How many pixels it is moved along what opened it. `0` when unset. |
| `.Side` | `.Top` `.Right` `.Bottom` `.Left` | The side of what opened it that it opens on. `bottom` when unset. |
| `.SideOffset` | `int` | How many pixels it keeps from what opened it. `4` when unset. |

### DropdownMenuGroup

shadcn's `DropdownMenuGroup`: a `<div>`.

### DropdownMenuLabel

shadcn's `DropdownMenuLabel`: a `<div>`.

| Step | Takes | |
|---|---|---|
| `.Inset` | `bool` | Whether it is indented, in line with rows that have an icon. |

### DropdownMenuItem

shadcn's `DropdownMenuItem`: a row that runs something, or, with an `Href`, goes somewhere. The runtime's arrows, letters and Enter reach it.

| Step | Takes | |
|---|---|---|
| `.Inset` | `bool` | Whether its words are indented, in line with rows that have an icon. |
| `.Variant` | `.Destructive` | How it is drawn: `.Destructive` for what can't be undone. `default` when unset. |
| `.Disabled` | `bool` | Whether it is shown and can't be chosen. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### DropdownMenuSub

shadcn's `DropdownMenuSub`: a row and the menu that opens beside it.

### DropdownMenuSubTrigger

shadcn's `DropdownMenuSubTrigger`: the row that opens a menu beside it.

| Step | Takes | |
|---|---|---|
| `.Inset` | `bool` | Whether its words are indented, in line with rows that have an icon. |
| `.Disabled` | `bool` | Whether it is shown and can't be chosen. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### DropdownMenuSubContent

shadcn's `DropdownMenuSubContent`: the menu beside the row.

### DropdownMenuCheckboxItem

shadcn's `DropdownMenuCheckboxItem`: a row that is on or off. The menu stays open.

| Step | Takes | |
|---|---|---|
| `.Inset` | `bool` | Whether its words are indented, in line with rows that have an icon. |
| `.Checked` | `bool` | Whether it is on. |
| `.Bind` | `Expression<Func<bool>>` | The member that says whether it is on. |
| `.OnCheckedChange` | `Callback<bool>` | Runs with whether it is on, once that changed. |
| `.Disabled` | `bool` | Whether it is shown and can't be chosen. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### DropdownMenuRadioGroup

shadcn's `DropdownMenuRadioGroup`: rows of which one is chosen. The menu stays open.

| Step | Takes | |
|---|---|---|
| `.Value` | `string` | The chosen row's `Value`. |
| `.Bind` | `Expression<Func<string>>` | The member that holds the chosen row's `Value`. |
| `.OnValueChange` | `Callback<string>` | Runs with the chosen row's `Value`. |

### DropdownMenuRadioItem

shadcn's `DropdownMenuRadioItem`: one of the group's rows.

| Step | Takes | |
|---|---|---|
| `.Inset` | `bool` | Whether its words are indented, in line with rows that have an icon. |
| `.Value` | `string` | What the group's `Value` is when it is chosen. |
| `.Disabled` | `bool` | Whether it is shown and can't be chosen. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### DropdownMenuSeparator

shadcn's `DropdownMenuSeparator`: a `<div>`.

### DropdownMenuShortcut

shadcn's `DropdownMenuShortcut`: a `<span>`.
