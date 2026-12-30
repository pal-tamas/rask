# Navigation Menu

A collection of links for navigating websites.

<!-- example:navigation-menu-demo -->

```csharp
protected override Component? Render()
{
    var components = new[]
    {
        new { Title = "Alert Dialog", Href = "/docs/primitives/alert-dialog", Description = "A modal dialog that interrupts the user with important content and expects a response." },
        new { Title = "Hover Card", Href = "/docs/primitives/hover-card", Description = "For sighted users to preview content available behind a link." },
        new { Title = "Progress", Href = "/docs/primitives/progress", Description = "Displays an indicator showing the completion progress of a task, typically displayed as a progress bar." },
        new { Title = "Scroll-area", Href = "/docs/primitives/scroll-area", Description = "Visually or semantically separates content." },
        new { Title = "Tabs", Href = "/docs/primitives/tabs", Description = "A set of layered sections of content—known as tab panels—that are displayed one at a time." },
        new { Title = "Tooltip", Href = "/docs/primitives/tooltip", Description = "A popup that displays information related to an element when the element receives keyboard focus or the mouse hovers over it." },
    };

    return Ui.NavigationMenu[
        Ui.NavigationMenuList[
            Ui.NavigationMenuItem[
                Ui.NavigationMenuTrigger["Getting started"],
                Ui.NavigationMenuContent[
                    Ul.Class("w-96")[
                        ListItem("Introduction", "/docs", "Re-usable components built with Tailwind CSS."),
                        ListItem("Installation", "/docs/installation", "How to install dependencies and structure your app."),
                        ListItem("Typography", "/docs/primitives/typography", "Styles for headings, paragraphs, lists...etc")
                    ]
                ]
            ],
            Ui.NavigationMenuItem.Class("hidden md:flex")[
                Ui.NavigationMenuTrigger["Components"],
                Ui.NavigationMenuContent[
                    Ul.Class("grid w-[400px] gap-2 md:w-[500px] md:grid-cols-2 lg:w-[600px]")[
                        components.Select(component => ListItem(component.Title, component.Href, component.Description).Key(component.Title))
                    ]
                ]
            ],
            Ui.NavigationMenuItem[
                Ui.NavigationMenuTrigger["With Icon"],
                Ui.NavigationMenuContent[
                    Ul.Class("grid w-[200px]")[
                        Li[
                            Ui.NavigationMenuLink.Href("#").Class("flex-row items-center gap-2")[Lucide.CircleAlert, "Backlog"],
                            Ui.NavigationMenuLink.Href("#").Class("flex-row items-center gap-2")[Lucide.CircleDashed, "To Do"],
                            Ui.NavigationMenuLink.Href("#").Class("flex-row items-center gap-2")[Lucide.CircleCheck, "Done"]
                        ]
                    ]
                ]
            ],
            Ui.NavigationMenuItem[
                Ui.NavigationMenuLink.Class(Ui.NavigationMenuTriggerStyle).Href("/docs")["Docs"]
            ]
        ]
    ];
}

private static Component ListItem(string title, string href, Component? children) =>
    Li[
        Ui.NavigationMenuLink.Href(href)[
            Div.Class("flex flex-col gap-1 text-sm")[
                Div.Class("leading-none font-medium")[title],
                Div.Class("line-clamp-2 text-muted-foreground")[children]
            ]
        ]
    ];
```

## Usage

```csharp
Ui.NavigationMenu[
    Ui.NavigationMenuList[
        Ui.NavigationMenuItem[
            Ui.NavigationMenuTrigger["Item One"],
            Ui.NavigationMenuContent[
                Ui.NavigationMenuLink["Link"]
            ]
        ]
    ]
]
```

## Composition

Use the following composition to build a `NavigationMenu`:

```text
NavigationMenu
├── NavigationMenuList
│   ├── NavigationMenuItem
│   │   ├── NavigationMenuTrigger
│   │   └── NavigationMenuContent
│   │       ├── NavigationMenuLink
│   │       └── NavigationMenuLink
│   └── NavigationMenuItem
│       └── NavigationMenuLink
└── NavigationMenuIndicator
```

## Link Component

```csharp
Ui.NavigationMenuItem[
    Ui.NavigationMenuLink.Class(Ui.NavigationMenuTriggerStyle).Href("/docs")["Documentation"]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### NavigationMenu

shadcn's `NavigationMenu`: the site's own links in a row, some of which open a panel of more. The pointer opens it, and so do a press and the arrow down.

| Step | Takes | |
|---|---|---|
| `.Align` | `.Start` `.Center` `.End` | Which edge of what opened it that it lines up with. `start` when unset. |

### NavigationMenuList

shadcn's `NavigationMenuList`: a `<ul>`.

### NavigationMenuItem

shadcn's `NavigationMenuItem`.

### NavigationMenuTrigger

shadcn's `NavigationMenuTrigger`.

| Step | Takes | |
|---|---|---|
| `.Disabled` | `bool` | Whether it opens nothing now. |

### NavigationMenuContent

shadcn's `NavigationMenuContent`.

### NavigationMenuPositioner

shadcn's `NavigationMenuPositioner`.

| Step | Takes | |
|---|---|---|
| `.Side` | `.Top` `.Right` `.Bottom` `.Left` | The side of what opened it that it opens on. `bottom` when unset. |
| `.SideOffset` | `int` | How many pixels it keeps from what opened it. `8` when unset. |
| `.Align` | `.Start` `.Center` `.End` | Which edge of what opened it that it lines up with. `start` when unset. |
| `.AlignOffset` | `int` | How many pixels it is moved along what opened it. `0` when unset. |

### NavigationMenuLink

shadcn's `NavigationMenuLink`: a part that is a link once it is given an address, and looks the same.

| Step | Takes | |
|---|---|---|
| `.Active` | `bool` | Whether it leads to the page that is shown. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### NavigationMenuIndicator

shadcn's `NavigationMenuIndicator`: a `<span>`.
