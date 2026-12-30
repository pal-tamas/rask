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



| Step | Takes | |
|---|---|---|
| `.IsActive` | `bool` | Whether it is the page shown. |
| `.Type` | `.Submit` `.Reset` | What pressing it does to the form it is in. |
| `.Disabled` | `bool` | Whether it is disabled, so the browser refuses the press. |
| `.Variant` | `.Default` `.Outline` `.Secondary` `.Ghost` `.Destructive` `.Link` | shadcn's `variant`; `default` when unset. |
| `.Size` | `.Xs` `.Sm` `.Lg` `.Icon` `.IconXs` `.IconSm` `.IconLg` | shadcn's `size`; `default` when unset. |

### PaginationPrevious

shadcn's `PaginationPrevious`: a page of the list, by its address, or by what a press runs where the page turns its rows where it stands. With neither there is no page that way.

| Step | Takes | |
|---|---|---|
| `.Text` | `string` | Its words. `Previous` when unset. |
| `.IsActive` | `bool` | Whether it is the page shown. |
| `.Type` | `.Submit` `.Reset` | What pressing it does to the form it is in. |
| `.Disabled` | `bool` | Whether it is disabled, so the browser refuses the press. |
| `.Variant` | `.Default` `.Outline` `.Secondary` `.Ghost` `.Destructive` `.Link` | shadcn's `variant`; `default` when unset. |
| `.Size` | `.Xs` `.Sm` `.Lg` `.Icon` `.IconXs` `.IconSm` `.IconLg` | shadcn's `size`; `default` when unset. |

### PaginationNext

shadcn's `PaginationNext`: a page of the list, by its address, or by what a press runs where the page turns its rows where it stands. With neither there is no page that way.

| Step | Takes | |
|---|---|---|
| `.Text` | `string` | Its words. `Next` when unset. |
| `.IsActive` | `bool` | Whether it is the page shown. |
| `.Type` | `.Submit` `.Reset` | What pressing it does to the form it is in. |
| `.Disabled` | `bool` | Whether it is disabled, so the browser refuses the press. |
| `.Variant` | `.Default` `.Outline` `.Secondary` `.Ghost` `.Destructive` `.Link` | shadcn's `variant`; `default` when unset. |
| `.Size` | `.Xs` `.Sm` `.Lg` `.Icon` `.IconXs` `.IconSm` `.IconLg` | shadcn's `size`; `default` when unset. |

### PaginationEllipsis

shadcn's `PaginationEllipsis`.
