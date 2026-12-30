# Breadcrumb

Displays the path to the current resource using a hierarchy of links.

<!-- example:breadcrumb-demo p-2 -->

```csharp
Ui.Breadcrumb[
    Ui.BreadcrumbList[
        Ui.BreadcrumbItem[
            Ui.BreadcrumbLink.Href("#")["Home"]
        ],
        Ui.BreadcrumbSeparator,
        Ui.BreadcrumbItem[
            Ui.DropdownMenu[
                Ui.DropdownMenuTrigger[
                    Ui.Button.IconSm.Ghost[
                        Ui.BreadcrumbEllipsis,
                        Span.Class("sr-only")["Toggle menu"]
                    ]
                ],
                Ui.DropdownMenuContent.Align(Ui.Align.Start)[
                    Ui.DropdownMenuGroup[
                        Ui.DropdownMenuItem["Documentation"],
                        Ui.DropdownMenuItem["Themes"],
                        Ui.DropdownMenuItem["GitHub"]
                    ]
                ]
            ]
        ],
        Ui.BreadcrumbSeparator,
        Ui.BreadcrumbItem[
            Ui.BreadcrumbLink.Href("#")["Components"]
        ],
        Ui.BreadcrumbSeparator,
        Ui.BreadcrumbItem[
            Ui.BreadcrumbPage["Breadcrumb"]
        ]
    ]
]
```

## Usage

```csharp
Ui.Breadcrumb[
    Ui.BreadcrumbList[
        Ui.BreadcrumbItem[
            Ui.BreadcrumbLink.Href("/")["Home"]
        ],
        Ui.BreadcrumbSeparator,
        Ui.BreadcrumbItem[
            Ui.BreadcrumbLink.Href("/components")["Components"]
        ],
        Ui.BreadcrumbSeparator,
        Ui.BreadcrumbItem[
            Ui.BreadcrumbPage["Breadcrumb"]
        ]
    ]
]
```

## Composition

Use the following composition to build a `Breadcrumb`:

```text
Breadcrumb
└── BreadcrumbList
    ├── BreadcrumbItem
    │   └── BreadcrumbLink
    ├── BreadcrumbSeparator
    ├── BreadcrumbItem
    │   └── BreadcrumbLink
    ├── BreadcrumbSeparator
    └── BreadcrumbItem
        └── BreadcrumbPage
```

## Basic

A basic breadcrumb with a home link and a components link.

<!-- example:breadcrumb-basic -->

```csharp
Ui.Breadcrumb[
    Ui.BreadcrumbList[
        Ui.BreadcrumbItem[
            Ui.BreadcrumbLink.Href("#")["Home"]
        ],
        Ui.BreadcrumbSeparator,
        Ui.BreadcrumbItem[
            Ui.BreadcrumbLink.Href("#")["Components"]
        ],
        Ui.BreadcrumbSeparator,
        Ui.BreadcrumbItem[
            Ui.BreadcrumbPage["Breadcrumb"]
        ]
    ]
]
```

## Custom separator

Use a custom component as `children` for `BreadcrumbSeparator` to create a custom separator.

<!-- example:breadcrumb-separator -->

```csharp
Ui.Breadcrumb[
    Ui.BreadcrumbList[
        Ui.BreadcrumbItem[
            Ui.BreadcrumbLink.Href("/")["Home"]
        ],
        Ui.BreadcrumbSeparator[Lucide.Dot],
        Ui.BreadcrumbItem[
            Ui.BreadcrumbLink.Href("/components")["Components"]
        ],
        Ui.BreadcrumbSeparator[Lucide.Dot],
        Ui.BreadcrumbItem[
            Ui.BreadcrumbPage["Breadcrumb"]
        ]
    ]
]
```

## Dropdown

You can compose `BreadcrumbItem` with a `DropdownMenu` to create a dropdown in the breadcrumb.

<!-- example:breadcrumb-dropdown -->

```csharp
Ui.Breadcrumb[
    Ui.BreadcrumbList[
        Ui.BreadcrumbItem[
            Ui.BreadcrumbLink.Href("/")["Home"]
        ],
        Ui.BreadcrumbSeparator[Lucide.Dot],
        Ui.BreadcrumbItem[
            Ui.DropdownMenu[
                Ui.DropdownMenuTrigger[Button.Class("flex items-center gap-1")["Components", Lucide.ChevronDown.Class("size-3.5")]],
                Ui.DropdownMenuContent.Align(Ui.Align.Start)[
                    Ui.DropdownMenuGroup[
                        Ui.DropdownMenuItem["Documentation"],
                        Ui.DropdownMenuItem["Themes"],
                        Ui.DropdownMenuItem["GitHub"]
                    ]
                ]
            ]
        ],
        Ui.BreadcrumbSeparator[Lucide.Dot],
        Ui.BreadcrumbItem[
            Ui.BreadcrumbPage["Breadcrumb"]
        ]
    ]
]
```

## Collapsed

We provide a `BreadcrumbEllipsis` component to show a collapsed state when the breadcrumb is too long.

<!-- example:breadcrumb-ellipsis p-2 -->

```csharp
Ui.Breadcrumb[
    Ui.BreadcrumbList[
        Ui.BreadcrumbItem[
            Ui.BreadcrumbLink.Href("/")["Home"]
        ],
        Ui.BreadcrumbSeparator,
        Ui.BreadcrumbItem[Ui.BreadcrumbEllipsis],
        Ui.BreadcrumbSeparator,
        Ui.BreadcrumbItem[
            Ui.BreadcrumbLink.Href("/docs/components")["Components"]
        ],
        Ui.BreadcrumbSeparator,
        Ui.BreadcrumbItem[
            Ui.BreadcrumbPage["Breadcrumb"]
        ]
    ]
]
```

## Link component

<!-- example:breadcrumb-link -->

```csharp
Ui.Breadcrumb[
    Ui.BreadcrumbList[
        Ui.BreadcrumbItem[
            Ui.BreadcrumbLink.Href("#link-component")["Home"]
        ],
        Ui.BreadcrumbSeparator,
        Ui.BreadcrumbItem[
            Ui.BreadcrumbLink.Href("#link-component")["Components"]
        ],
        Ui.BreadcrumbSeparator,
        Ui.BreadcrumbItem[
            Ui.BreadcrumbPage["Breadcrumb"]
        ]
    ]
]
```

`Href` takes a page of the app, `Routes.OrdersPage()`, or any address; the app goes there without loading the page anew.

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Breadcrumb

shadcn's `Breadcrumb`: a `<nav>`.

The `Breadcrumb` component is the root navigation element that wraps all breadcrumb components.

### BreadcrumbList

shadcn's `BreadcrumbList`: a `<ol>`.

The `BreadcrumbList` component displays the ordered list of breadcrumb items.

### BreadcrumbItem

shadcn's `BreadcrumbItem`: a `<li>`.

The `BreadcrumbItem` component wraps individual breadcrumb items.

### BreadcrumbLink

A page on the way to this one.

The `BreadcrumbLink` component displays a clickable link in the breadcrumb.

| Step | Takes | |
|---|---|---|
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### BreadcrumbPage

shadcn's `BreadcrumbPage`: a `<span>`.

The `BreadcrumbPage` component displays the current page in the breadcrumb (non-clickable).

### BreadcrumbSeparator

shadcn's `BreadcrumbSeparator`: a `<li>`.

The `BreadcrumbSeparator` component displays a separator between breadcrumb items. You can pass custom children to override the default separator icon.

### BreadcrumbEllipsis

shadcn's `BreadcrumbEllipsis`: a `<span>`.

The `BreadcrumbEllipsis` component displays an ellipsis indicator for collapsed breadcrumb items.
