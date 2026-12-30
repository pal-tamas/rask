# Pagination

Pagination with page navigation, next and previous links.

<!-- example:pagination-demo -->

```csharp
Ui.Pagination[
    Ui.PaginationContent[
        Ui.PaginationItem[Ui.PaginationPrevious.Href("#")],
        Ui.PaginationItem[
            Ui.PaginationLink.Href("#")["1"]
        ],
        Ui.PaginationItem[
            Ui.PaginationLink.Href("#").IsActive()["2"]
        ],
        Ui.PaginationItem[
            Ui.PaginationLink.Href("#")["3"]
        ],
        Ui.PaginationItem[Ui.PaginationEllipsis],
        Ui.PaginationItem[Ui.PaginationNext.Href("#")]
    ]
]
```

## Usage

```csharp
Ui.Pagination[
    Ui.PaginationContent[
        Ui.PaginationItem[Ui.PaginationPrevious.Href("#")],
        Ui.PaginationItem[
            Ui.PaginationLink.Href("#")["1"]
        ],
        Ui.PaginationItem[
            Ui.PaginationLink.Href("#").IsActive()["2"]
        ],
        Ui.PaginationItem[
            Ui.PaginationLink.Href("#")["3"]
        ],
        Ui.PaginationItem[Ui.PaginationEllipsis],
        Ui.PaginationItem[Ui.PaginationNext.Href("#")]
    ]
]
```

## Composition

Use the following composition to build a `Pagination`:

```text
Pagination
└── PaginationContent
    ├── PaginationItem
    │   └── PaginationPrevious
    ├── PaginationItem
    │   └── PaginationLink
    ├── PaginationItem
    │   └── PaginationEllipsis
    └── PaginationItem
        └── PaginationNext
```

## Simple

A simple pagination with only page numbers.

<!-- example:pagination-simple -->

```csharp
Ui.Pagination[
    Ui.PaginationContent[
        Ui.PaginationItem[
            Ui.PaginationLink.Href("#")["1"]
        ],
        Ui.PaginationItem[
            Ui.PaginationLink.Href("#").IsActive()["2"]
        ],
        Ui.PaginationItem[
            Ui.PaginationLink.Href("#")["3"]
        ],
        Ui.PaginationItem[
            Ui.PaginationLink.Href("#")["4"]
        ],
        Ui.PaginationItem[
            Ui.PaginationLink.Href("#")["5"]
        ]
    ]
]
```

## Icons Only

Use just the previous and next buttons without page numbers. This is useful for data tables with a rows per page selector.

<!-- example:pagination-icons-only -->

```csharp
Div.Class("flex items-center justify-between gap-4")[
    Ui.Field.Horizontal.Class("w-fit")[
        Ui.FieldLabel.For("select-rows-per-page")["Rows per page"],
        Ui.Select.Value("25")[
            Ui.SelectTrigger.Class("w-20").Id("select-rows-per-page")[Ui.SelectValue],
            Ui.SelectContent.Align(Ui.Align.Start)[
                Ui.SelectGroup[
                    Ui.SelectItem.Value("10")["10"],
                    Ui.SelectItem.Value("25")["25"],
                    Ui.SelectItem.Value("50")["50"],
                    Ui.SelectItem.Value("100")["100"]
                ]
            ]
        ]
    ],
    Ui.Pagination.Class("mx-0 w-auto")[
        Ui.PaginationContent[
            Ui.PaginationItem[Ui.PaginationPrevious.Href("#")],
            Ui.PaginationItem[Ui.PaginationNext.Href("#")]
        ]
    ]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Pagination

shadcn's `Pagination`: a `<nav>`.

### PaginationContent

shadcn's `PaginationContent`: a `<ul>`.

### PaginationItem

shadcn's `PaginationItem`: a `<li>`.

### PaginationLink

shadcn's `PaginationLink`: a page of the list.

| Step | Takes | |
|---|---|---|
| `.Href` | `RouteUrl` | The page's address. |
| `.IsActive` | `bool` | Whether it is the page shown. |
| `.OnClick` | `Callback` | Runs when it is pressed, for a page that turns its rows where it stands. |

### PaginationPrevious

shadcn's `PaginationPrevious`.

| Step | Takes | |
|---|---|---|
| `.Href` | `RouteUrl` | The page before; none disables it. |
| `.Text` | `string` | Its words. |
| `.OnClick` | `Callback` | Runs when it is pressed, for a page that turns its rows where it stands. |

### PaginationNext

shadcn's `PaginationNext`.

| Step | Takes | |
|---|---|---|
| `.Href` | `RouteUrl` | The page after; none disables it. |
| `.Text` | `string` | Its words. |
| `.OnClick` | `Callback` | Runs when it is pressed, for a page that turns its rows where it stands. |

### PaginationEllipsis

shadcn's `PaginationEllipsis`.
