# Sidebar

A composable, themeable and customizable sidebar component.

import { ExternalLinkIcon } from "lucide-react"

<!-- block:sidebar-demo -->

```csharp
private static User CurrentUser => new User("shadcn", "m@example.com", "/img/person.svg");
private static Team[] Teams =>
[
    new("Acme Inc", Lucide.GalleryVerticalEnd, "Enterprise"),
    new("Acme Corp.", Lucide.AudioWaveform, "Startup"),
    new("Evil Corp.", Lucide.Command, "Free"),
];
private static NavMainItem[] NavMainItems =>
[
    new("Playground", "#", Lucide.SquareTerminal, [new("History", "#"), new("Starred", "#"), new("Settings", "#")], IsActive: true),
    new("Models", "#", Lucide.Bot, [new("Genesis", "#"), new("Explorer", "#"), new("Quantum", "#")]),
    new("Documentation", "#", Lucide.BookOpen, [new("Introduction", "#"), new("Get Started", "#"), new("Tutorials", "#"), new("Changelog", "#")]),
    new("Settings", "#", Lucide.Settings2, [new("General", "#"), new("Team", "#"), new("Billing", "#"), new("Limits", "#")]),
];
private static Project[] Projects =>
[
    new("Design Engineering", "#", Lucide.Frame),
    new("Sales & Marketing", "#", Lucide.PieChart),
    new("Travel", "#", Lucide.Map),
];
private Team ActiveTeam { get; set; } = Teams[0];

protected override Component? Render() =>
    Ui.SidebarProvider[
        Ui.Sidebar.Collapsible(Ui.SidebarCollapsible.Icon)[
            Ui.SidebarHeader[TeamSwitcher()],
            Ui.SidebarContent[NavMain(), NavProjects()],
            Ui.SidebarFooter[NavUser()],
            Ui.SidebarRail
        ],
        Ui.SidebarInset[
            Header.Class("flex h-16 shrink-0 items-center gap-2 transition-[width,height] ease-linear group-has-data-[collapsible=icon]/sidebar-wrapper:h-12")[
                Div.Class("flex items-center gap-2 px-4")[Ui.SidebarTrigger.Class("-ml-1")]
            ]
        ]
    ];

private Component TeamSwitcher() =>
    Ui.SidebarMenu[
        Ui.SidebarMenuItem[
            Ui.DropdownMenu[
                Ui.DropdownMenuTrigger[
                    Ui.SidebarMenuButton.Lg.Class("aria-expanded:bg-sidebar-accent aria-expanded:text-sidebar-accent-foreground")[
                        Div.Class("flex aspect-square size-8 items-center justify-center rounded-lg bg-sidebar-primary text-sidebar-primary-foreground")[
                            ActiveTeam.Logo.Class("size-4")
                        ],
                        Div.Class("grid flex-1 text-left text-sm leading-tight")[
                            Span.Class("truncate font-medium")[ActiveTeam.Name],
                            Span.Class("truncate text-xs")[ActiveTeam.Plan]
                        ],
                        Lucide.ChevronsUpDown.Class("ml-auto")
                    ]
                ],
                Ui.DropdownMenuContent.Class("w-(--radix-dropdown-menu-trigger-width) min-w-56 rounded-lg").Align(Ui.Align.Start).Side(Ui.Side.Right).SideOffset(4)[
                    Ui.DropdownMenuGroup[
                        Ui.DropdownMenuLabel.Class("text-xs text-muted-foreground")["Teams"],
                        Teams.Select((team, i) => Ui.DropdownMenuItem.Key(team.Name).OnClick(() => { ActiveTeam = team; }).Class("gap-2 p-2")[
                            Div.Class("flex size-6 items-center justify-center rounded-md border")[
                                team.Logo.Class("size-3.5 shrink-0")
                            ],
                            team.Name,
                            Ui.DropdownMenuShortcut[$"⌘{i + 1}"]
                        ])
                    ],
                    Ui.DropdownMenuSeparator,
                    Ui.DropdownMenuGroup[
                        Ui.DropdownMenuItem.Class("gap-2 p-2")[
                            Div.Class("flex size-6 items-center justify-center rounded-md border bg-transparent")[
                                Lucide.Plus.Class("size-4")
                            ],
                            Div.Class("font-medium text-muted-foreground")["Add team"]
                        ]
                    ]
                ]
            ]
        ]
    ];

private Component NavMain() =>
    Ui.SidebarGroup[
        Ui.SidebarGroupLabel["Platform"],
        Ui.SidebarMenu[
            NavMainItems.Select(item => Ui.Collapsible.Key(item.Title).Open(item.IsActive).Class("group/collapsible")[
                Ui.SidebarMenuItem[
                    Ui.CollapsibleTrigger[
                        Ui.SidebarMenuButton.Tooltip(item.Title)[
                            item.Icon,
                            Span[item.Title],
                            Lucide.ChevronRight.Class("ml-auto transition-transform duration-200 group-data-open/collapsible:rotate-90")
                        ]
                    ],
                    Ui.CollapsibleContent[
                        Ui.SidebarMenuSub[
                            item.Items.Select(subItem => Ui.SidebarMenuSubItem.Key(subItem.Title)[
                                Ui.SidebarMenuSubButton.Href(subItem.Url)[
                                    Span[subItem.Title]
                                ]
                            ])
                        ]
                    ]
                ]
            ])
        ]
    ];

private Component NavProjects() =>
    Ui.SidebarGroup.Class("group-data-[collapsible=icon]:hidden")[
        Ui.SidebarGroupLabel["Projects"],
        Ui.SidebarMenu[
            Projects.Select(item => Ui.SidebarMenuItem.Key(item.Name)[
                Ui.SidebarMenuButton.Href(item.Url)[
                    item.Icon,
                    Span[item.Name]
                ],
                Ui.DropdownMenu[
                    Ui.DropdownMenuTrigger[
                        Ui.SidebarMenuAction.ShowOnHover()[
                            Lucide.Ellipsis,
                            Span.Class("sr-only")["More"]
                        ]
                    ],
                    Ui.DropdownMenuContent.Class("w-48 rounded-lg").Side(Ui.Side.Right).Align(Ui.Align.Start)[
                        Ui.DropdownMenuItem[
                            Lucide.Folder.Class("text-muted-foreground"),
                            Span["View Project"]
                        ],
                        Ui.DropdownMenuItem[
                            Lucide.Forward.Class("text-muted-foreground"),
                            Span["Share Project"]
                        ],
                        Ui.DropdownMenuSeparator,
                        Ui.DropdownMenuItem[
                            Lucide.Trash2.Class("text-muted-foreground"),
                            Span["Delete Project"]
                        ]
                    ]
                ]
            ]),
            Ui.SidebarMenuItem[
                Ui.SidebarMenuButton.Class("text-sidebar-foreground/70")[
                    Lucide.Ellipsis.Class("text-sidebar-foreground/70"),
                    Span["More"]
                ]
            ]
        ]
    ];

private Component NavUser() =>
    Ui.SidebarMenu[
        Ui.SidebarMenuItem[
            Ui.DropdownMenu[
                Ui.DropdownMenuTrigger[
                    Ui.SidebarMenuButton.Lg.Class("aria-expanded:bg-sidebar-accent aria-expanded:text-sidebar-accent-foreground")[
                        Ui.Avatar.Class("h-8 w-8 rounded-lg")[
                            Ui.AvatarImage.Src(CurrentUser.Avatar).Alt(CurrentUser.Name),
                            Ui.AvatarFallback.Class("rounded-lg")["CN"]
                        ],
                        Div.Class("grid flex-1 text-left text-sm leading-tight")[
                            Span.Class("truncate font-medium")[CurrentUser.Name],
                            Span.Class("truncate text-xs")[CurrentUser.Email]
                        ],
                        Lucide.ChevronsUpDown.Class("ml-auto size-4")
                    ]
                ],
                Ui.DropdownMenuContent.Class("w-(--radix-dropdown-menu-trigger-width) min-w-56 rounded-lg").Side(Ui.Side.Right).Align(Ui.Align.End).SideOffset(4)[
                    Ui.DropdownMenuGroup[
                        Ui.DropdownMenuLabel.Class("p-0 font-normal")[
                            Div.Class("flex items-center gap-2 px-1 py-1.5 text-left text-sm")[
                                Ui.Avatar.Class("h-8 w-8 rounded-lg")[
                                    Ui.AvatarImage.Src(CurrentUser.Avatar).Alt(CurrentUser.Name),
                                    Ui.AvatarFallback.Class("rounded-lg")["CN"]
                                ],
                                Div.Class("grid flex-1 text-left text-sm leading-tight")[
                                    Span.Class("truncate font-medium")[CurrentUser.Name],
                                    Span.Class("truncate text-xs")[CurrentUser.Email]
                                ]
                            ]
                        ]
                    ],
                    Ui.DropdownMenuSeparator,
                    Ui.DropdownMenuGroup[
                        Ui.DropdownMenuItem[Lucide.Sparkles, "Upgrade to Pro"]
                    ],
                    Ui.DropdownMenuSeparator,
                    Ui.DropdownMenuGroup[
                        Ui.DropdownMenuItem[Lucide.BadgeCheck, "Account"],
                        Ui.DropdownMenuItem[Lucide.CreditCard, "Billing"],
                        Ui.DropdownMenuItem[Lucide.Bell, "Notifications"]
                    ],
                    Ui.DropdownMenuSeparator,
                    Ui.DropdownMenuGroup[
                        Ui.DropdownMenuItem[Lucide.LogOut, "Log out"]
                    ]
                ]
            ]
        ]
    ];

private sealed record User(string Name, string Email, string Avatar);

private sealed record Team(string Name, LucideIcon Logo, string Plan);

private sealed record NavMainItemItem(string Title, string Url);

private sealed record NavMainItem(string Title, string Url, LucideIcon Icon, NavMainItemItem[] Items, bool IsActive = false);

private sealed record Project(string Name, string Url, LucideIcon Icon);
```

Sidebars are one of the most complex components to build. They are central
to any application and often contain a lot of moving parts.

We now have a solid foundation to build on top of. Composable. Themeable. Customizable.

[Browse the Blocks Library](/blocks).

## Usage

```csharp
Ui.Sidebar[
    Ui.SidebarHeader,
    Ui.SidebarContent[Ui.SidebarGroup, Ui.SidebarGroup],
    Ui.SidebarFooter
]
```

`Ui.SidebarTrigger`, `Ui.SidebarRail` and Ctrl+B or Cmd+B open and close the sidebar in the browser, with no wait. The browser remembers it for a week, and the next page is drawn as it was left. On a phone the same sidebar is a sheet over the page, which closes when a link in it is followed.

A link to a page of the app is lit while that page is on screen. Give the words a `Span`, so a long one is cut and not wrapped.

## Composition

Use the following composition to build a `Sidebar` layout:

```text
SidebarProvider
├── Sidebar
│   ├── SidebarHeader
│   ├── SidebarContent
│   │   ├── SidebarGroup
│   │   │   ├── SidebarGroupLabel
│   │   │   ├── SidebarGroupAction
│   │   │   ├── SidebarGroupContent
│   │   │   └── SidebarMenu
│   │   │       ├── SidebarMenuItem
│   │   │       │   ├── SidebarMenuButton
│   │   │       │   ├── SidebarMenuAction
│   │   │       │   └── SidebarMenuBadge
│   │   │       └── SidebarMenuItem
│   │   │           ├── SidebarMenuButton
│   │   │           └── SidebarMenuSub
│   │   │               ├── SidebarMenuSubItem
│   │   │               └── SidebarMenuSubItem
│   │   └── SidebarGroup
│   │       └── SidebarMenu
│   │           ├── SidebarMenuItem
│   │           └── SidebarMenuItem
│   ├── SidebarFooter
│   └── SidebarRail
├── SidebarInset
└── SidebarTrigger
```

## Structure

- **SidebarProvider** — Handles collapsible state and provides sidebar context to child components.
- **Sidebar** — The main collapsible sidebar panel.
- **SidebarHeader** — Sticky at the top; use for branding, titles, or workspace switchers.
- **SidebarFooter** — Sticky at the bottom; use for user menus, settings, or actions.
- **SidebarContent** — Scrollable region between the header and footer.
- **SidebarGroup** — Groups related navigation with optional label, action, and content areas.
- **SidebarMenu** / **SidebarMenuItem** — Menu structure for links, badges, actions, and nested submenus.
- **SidebarRail** — Resize handle for adjusting sidebar width when applicable.
- **SidebarInset** — Wraps main content when using the `inset` variant.
- **SidebarTrigger** — Control that toggles the sidebar open or collapsed.

## SidebarProvider

The `SidebarProvider` component is used to provide the sidebar context to the `Sidebar` component. You should always wrap your application in a `SidebarProvider` component.

### Width

```csharp
Ui.SidebarProvider.Style("--sidebar-width:20rem;--sidebar-width-mobile:20rem")[Ui.Sidebar]
```

`--sidebar-width` and `--sidebar-width-mobile` on the provider say how wide its sidebar is.

### Keyboard Shortcut

To trigger the sidebar, you use the `cmd+b` keyboard shortcut on Mac and `ctrl+b` on Windows.

Ctrl+B, or Cmd+B on a Mac, opens and closes it.

## Sidebar

The main `Sidebar` component used to render a collapsible sidebar.

### Props

**Note:** If you use the `inset` variant, remember to wrap your main content in a `SidebarInset` component.

```csharp
Ui.SidebarProvider[
    Ui.Sidebar.Inset,
    Ui.SidebarInset[
        Main[
            Children ?? []
        ]
    ]
]
```

## SidebarHeader

Use the `SidebarHeader` component to add a sticky header to the sidebar.

```csharp
Ui.Sidebar[
    Ui.SidebarHeader[
        Ui.SidebarMenu[
            Ui.SidebarMenuItem[
                Ui.DropdownMenu[
                    Ui.DropdownMenuTrigger[Ui.SidebarMenuButton["Select Workspace", Lucide.ChevronDown.Class("ml-auto")]],
                    Ui.DropdownMenuContent[
                        Ui.DropdownMenuItem[
                            Span["Acme Inc"]
                        ]
                    ]
                ]
            ]
        ]
    ]
]
```

## SidebarFooter

Use the `SidebarFooter` component to add a sticky footer to the sidebar.

```csharp
Ui.Sidebar[
    Ui.SidebarFooter[
        Ui.SidebarMenu[
            Ui.SidebarMenuItem[
                Ui.SidebarMenuButton[Lucide.User, " Username"]
            ]
        ]
    ]
]
```

## SidebarContent

The `SidebarContent` component is used to wrap the content of the sidebar. This is where you add your `SidebarGroup` components. It is scrollable.

```csharp
Ui.Sidebar[
    Ui.SidebarContent[Ui.SidebarGroup, Ui.SidebarGroup]
]
```

## SidebarGroup

Use the `SidebarGroup` component to create a section within the sidebar.

A `SidebarGroup` has a `SidebarGroupLabel`, a `SidebarGroupContent` and an optional `SidebarGroupAction`.

```csharp
Ui.SidebarGroup[
    Ui.SidebarGroupLabel["Application"],
    Ui.SidebarGroupAction[
        Lucide.Plus,
        " ",
        Span.Class("sr-only")["Add Project"]
    ],
    Ui.SidebarGroupContent
]
```

To make a `SidebarGroup` collapsible, wrap it in a `Collapsible`.

```csharp
Ui.Collapsible.Open().Class("group/collapsible")[
    Ui.SidebarGroup[
        Ui.CollapsibleTrigger[
            Ui.SidebarGroupLabel[
                "Help",
                Lucide.ChevronDown.Class("ml-auto transition-transform group-data-open/collapsible:rotate-180")
            ]
        ],
        Ui.CollapsibleContent[Ui.SidebarGroupContent]
    ]
]
```

## SidebarMenu

The `SidebarMenu` component is used for building a menu within a `SidebarGroup`.

## SidebarMenuButton

The `SidebarMenuButton` component is used to render a menu button within a `SidebarMenuItem`.

Use `.IsActive` to mark a menu item as active.

```csharp
Ui.SidebarMenuButton.IsActive().Href("#")["Home"]
```

With an address it is a link, lit while its page is shown.

## SidebarMenuAction

The `SidebarMenuAction` component is used to render a menu action within a `SidebarMenuItem`.

```csharp
Ui.SidebarMenuItem[
    Ui.SidebarMenuButton.Href("#")[
        Lucide.Home,
        Span["Home"]
    ],
    Ui.SidebarMenuAction[
        Lucide.Plus,
        " ",
        Span.Class("sr-only")["Add Project"]
    ]
]
```

## SidebarMenuSub

The `SidebarMenuSub` component is used to render a submenu within a `SidebarMenu`.

```csharp
Ui.SidebarMenuItem[
    Ui.SidebarMenuButton,
    Ui.SidebarMenuSub[
        Ui.SidebarMenuSubItem[Ui.SidebarMenuSubButton]
    ]
]
```

## SidebarMenuBadge

The `SidebarMenuBadge` component is used to render a badge within a `SidebarMenuItem`.

```csharp
Ui.SidebarMenuItem[
    Ui.SidebarMenuButton,
    Ui.SidebarMenuBadge["24"]
]
```

## SidebarMenuSkeleton

The `SidebarMenuSkeleton` component is used to render a skeleton for a `SidebarMenu`.

```csharp
Ui.SidebarMenu[
    Enumerable.Range(0, 5).Select(i => Ui.SidebarMenuItem.Key(i)[Ui.SidebarMenuSkeleton])
]
```

## SidebarTrigger

Use the `SidebarTrigger` component to render a button that toggles the sidebar.

## SidebarRail

The `SidebarRail` component is used to render a rail within a `Sidebar`. This rail can be used to toggle the sidebar.

```csharp
Ui.Sidebar[
    Ui.SidebarHeader,
    Ui.SidebarContent[Ui.SidebarGroup],
    Ui.SidebarFooter,
    Ui.SidebarRail
]
```

## Controlled Sidebar

```csharp
private bool Open { get; set; }

protected override Component? Render() =>
    Ui.SidebarProvider.Bind(() => Open)[Ui.Sidebar];
```

Bound, the member is written as the reader opens and closes the sidebar.

```csharp
Ui.SidebarProvider[
    Ui.Sidebar[
        Ui.SidebarContent[
            Ui.SidebarGroup[
                Ui.SidebarMenu[
                    Ui.SidebarMenuItem[Ui.SidebarMenuButton.Href("/")[Lucide.House, Span["Home"]]]
                ]
            ]
        ]
    ],
    Ui.SidebarInset[Ui.SidebarTrigger, P["The page"]]
]
```

## Theming

We use the following CSS variables to theme the sidebar.

```css
:root {
  --sidebar: oklch(0.985 0 0);
  --sidebar-foreground: oklch(0.145 0 0);
  --sidebar-primary: oklch(0.205 0 0);
  --sidebar-primary-foreground: oklch(0.985 0 0);
  --sidebar-accent: oklch(0.97 0 0);
  --sidebar-accent-foreground: oklch(0.205 0 0);
  --sidebar-border: oklch(0.922 0 0);
  --sidebar-ring: oklch(0.708 0 0);
}

.dark {
  --sidebar: oklch(0.205 0 0);
  --sidebar-foreground: oklch(0.985 0 0);
  --sidebar-primary: oklch(0.488 0.243 264.376);
  --sidebar-primary-foreground: oklch(0.985 0 0);
  --sidebar-accent: oklch(0.269 0 0);
  --sidebar-accent-foreground: oklch(0.985 0 0);
  --sidebar-border: oklch(1 0 0 / 10%);
  --sidebar-ring: oklch(0.439 0 0);
}
```

## Styling

Here are some tips for styling the sidebar based on different states.

```csharp
Ui.Sidebar.Collapsible(Ui.SidebarCollapsible.Icon)[
    Ui.SidebarContent[
        Ui.SidebarGroup.Class("group-data-[collapsible=icon]:hidden")
    ]
]
```

```csharp
Ui.SidebarMenuItem[
    Ui.SidebarMenuButton,
    Ui.SidebarMenuAction.Class("peer-data-[active=true]/menu-button:opacity-100")
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### SidebarProvider

shadcn's `SidebarProvider`: what an app's layout is written in, its `Ui.Sidebar` and its page beside each other.

| Step | Takes | |
|---|---|---|
| `.Open` | `bool` | Whether it is open for who has never closed it; open when unset. |
| `.Bind` | `Expression<Func<bool>>` | The member that says whether it is open. It wins over what the browser remembers. |
| `.OnOpenChange` | `Callback<bool>` | Runs with whether it is open, once that changed. |

### Sidebar

shadcn's `Sidebar`: the panel at the side of the page, a sheet over it on a phone.

| Step | Takes | |
|---|---|---|
| `.Side` | `.Right` | The side of the page it stands on; the left when unset. |
| `.Variant` | `.Floating` `.Inset` | How it stands beside the page: against its edge, `Floating` over it, or `Inset`, where the page is the card. |
| `.Collapsible` | `.Icon` `.None` | What closing it leaves: nothing when unset, its icons with `Icon`. `None` can't be closed. |

### SidebarTrigger

shadcn's `SidebarTrigger`: the button that opens and closes the sidebar. A button written inside takes its place.

| Step | Takes | |
|---|---|---|
| `.OnClick` | `Callback` | Runs when it is pressed, beside what it does. |

### SidebarRail

shadcn's `SidebarRail`: the sidebar's edge, which opens and closes it when it is pressed. The keyboard has the trigger.

| Step | Takes | |
|---|---|---|
| `.Disabled` | `bool` | Whether it is disabled, so the browser refuses the press. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### SidebarInset

shadcn's `SidebarInset`: a `<main>`.

### SidebarInput

shadcn's `SidebarInput`: a search in a sidebar. It binds as `UiInput` does.

| Step | Takes | |
|---|---|---|
| `.Placeholder` | `string` | Shown while it is empty. |
| `.ReadOnly` | `bool` | Whether it is shown and can't be changed. |
| `.Required` | `bool` | Whether the browser asks for it before it submits. |
| `.Autofocus` | `bool` | Whether it takes the focus as it arrives. |
| `.MaxLength` | `int` | The most characters it takes. |
| `.Pattern` | `string` | The regular expression the browser holds what is typed against, before it submits. |
| `.Autocomplete` | `string` | What the browser may fill it with. |
| `.Type` | `InputType` | What it is for: an e-mail address, a password, a file. |
| `.Live` | `bool` | In a bound field: writes the member as the reader types. |
| `.Blur` | `bool` | In a bound field: writes the member as the reader leaves it. |
| `.Disabled` | `bool` | Whether it takes no input. |
| `.Name` | `string` | What it is posted under, in a form of the browser's own. |
| `.Bind` | `Expression<Func<T>>` | The member it reads and writes. |
| `.Validate` | `Validator<T>` | A rule for the member, run when its value arrives. |
| `.AfterBind` | `Callback<T>` | Runs after the member was written. |
| `.Value` | `T` | What it holds, where the page keeps it. |
| `.OnChange` | `Callback<T>` | Runs with the new value, where the page keeps it. |

### SidebarHeader

shadcn's `SidebarHeader`: a `<div>`.

### SidebarFooter

shadcn's `SidebarFooter`: a `<div>`.

### SidebarSeparator

shadcn's `SidebarSeparator`: a `<div>`.

### SidebarContent

shadcn's `SidebarContent`: a `<div>`.

### SidebarGroup

shadcn's `SidebarGroup`: a `<div>`.

### SidebarGroupLabel

shadcn's `SidebarGroupLabel`: a group's heading. In a `Ui.CollapsibleTrigger` it is the button that folds the group.

### SidebarGroupAction

shadcn's `SidebarGroupAction`: a small button at the end of a group's heading. One with an icon alone needs a name: `.Aria("label", …)`.

| Step | Takes | |
|---|---|---|
| `.Disabled` | `bool` | Whether it is disabled, so the browser refuses the press. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### SidebarGroupContent

shadcn's `SidebarGroupContent`: a `<div>`.

### SidebarMenu

shadcn's `SidebarMenu`: a `<ul>`.

### SidebarMenuItem

shadcn's `SidebarMenuItem`: a `<li>`.

### SidebarMenuButton

shadcn's `SidebarMenuButton`: a row's button, and a link once it is given an address.

| Step | Takes | |
|---|---|---|
| `.Tooltip` | `string` | The words beside its icon while the sidebar shows icons alone. |
| `.Variant` | `.Outline` | How it is drawn. `default` when unset. |
| `.Size` | `.Sm` `.Lg` | How large it is. `default` when unset. |
| `.IsActive` | `bool` | Whether it is the page on screen. Unset, a link knows by its address; say it for a page beneath it. |
| `.Disabled` | `bool` | Whether it is disabled, so the browser refuses the press. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### SidebarMenuAction

shadcn's `SidebarMenuAction`: a small button at the end of a row, beside the row's own. One with an icon alone needs a name: `.Aria("label", …)`.

| Step | Takes | |
|---|---|---|
| `.ShowOnHover` | `bool` | Whether it is seen only while the pointer or the keyboard is on its row; a phone always shows it. `false` when unset. |
| `.Disabled` | `bool` | Whether it is disabled, so the browser refuses the press. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### SidebarMenuBadge

shadcn's `SidebarMenuBadge`: a `<div>`.

### SidebarMenuSkeleton

shadcn's `SidebarMenuSkeleton`: a row that is still being read.

| Step | Takes | |
|---|---|---|
| `.ShowIcon` | `bool` | Whether the row has an icon. `false` when unset. |

### SidebarMenuSub

shadcn's `SidebarMenuSub`: a `<ul>`.

### SidebarMenuSubItem

shadcn's `SidebarMenuSubItem`: a `<li>`.

### SidebarMenuSubButton

shadcn's `SidebarMenuSubButton`: a row of a menu beneath a row.

| Step | Takes | |
|---|---|---|
| `.Size` | `.Sm` | How large it is. `md` when unset. |
| `.IsActive` | `bool` | Whether it is the page on screen. Unset, a link knows by its address; say it for a page beneath it. |
| `.Disabled` | `bool` | Whether it is disabled, so the browser refuses the press. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |
