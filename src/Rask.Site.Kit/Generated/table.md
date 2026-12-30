# Table

A responsive table component.

<!-- example:table-demo min-h-[30rem] -->

```csharp
var invoices = new[]
{
    new { Invoice = "INV001", PaymentStatus = "Paid", TotalAmount = "$250.00", PaymentMethod = "Credit Card" },
    new { Invoice = "INV002", PaymentStatus = "Pending", TotalAmount = "$150.00", PaymentMethod = "PayPal" },
    new { Invoice = "INV003", PaymentStatus = "Unpaid", TotalAmount = "$350.00", PaymentMethod = "Bank Transfer" },
    new { Invoice = "INV004", PaymentStatus = "Paid", TotalAmount = "$450.00", PaymentMethod = "Credit Card" },
    new { Invoice = "INV005", PaymentStatus = "Paid", TotalAmount = "$550.00", PaymentMethod = "PayPal" },
    new { Invoice = "INV006", PaymentStatus = "Pending", TotalAmount = "$200.00", PaymentMethod = "Bank Transfer" },
    new { Invoice = "INV007", PaymentStatus = "Unpaid", TotalAmount = "$300.00", PaymentMethod = "Credit Card" },
};

return Ui.Table[
    Ui.TableCaption["A list of your recent invoices."],
    Ui.TableHeader[
        Ui.TableRow[
            Ui.TableHead.Class("w-[100px]")["Invoice"],
            Ui.TableHead["Status"],
            Ui.TableHead["Method"],
            Ui.TableHead.Class("text-right")["Amount"]
        ]
    ],
    Ui.TableBody[
        invoices.Select(invoice => Ui.TableRow.Key(invoice.Invoice)[
            Ui.TableCell.Class("font-medium")[invoice.Invoice],
            Ui.TableCell[invoice.PaymentStatus],
            Ui.TableCell[invoice.PaymentMethod],
            Ui.TableCell.Class("text-right")[invoice.TotalAmount]
        ])
    ],
    Ui.TableFooter[
        Ui.TableRow[
            Ui.TableCell.ColSpan(3)["Total"],
            Ui.TableCell.Class("text-right")["$2,500.00"]
        ]
    ]
];
```

## Usage

```csharp
Ui.Table[
    Ui.TableCaption["A list of your recent invoices."],
    Ui.TableHeader[
        Ui.TableRow[
            Ui.TableHead.Class("w-[100px]")["Invoice"],
            Ui.TableHead["Status"],
            Ui.TableHead["Method"],
            Ui.TableHead.Class("text-right")["Amount"]
        ]
    ],
    Ui.TableBody[
        Ui.TableRow[
            Ui.TableCell.Class("font-medium")["INV001"],
            Ui.TableCell["Paid"],
            Ui.TableCell["Credit Card"],
            Ui.TableCell.Class("text-right")["$250.00"]
        ]
    ]
]
```

## Composition

Use the following composition to build a `Table`:

```text
Table
├── TableCaption
├── TableHeader
│   └── TableRow
│       ├── TableHead
│       ├── TableHead
│       ├── TableHead
│       └── TableHead
├── TableBody
│   ├── TableRow
│   │   ├── TableCell
│   │   ├── TableCell
│   │   ├── TableCell
│   │   └── TableCell
│   └── TableRow
│       ├── TableCell
│       ├── TableCell
│       ├── TableCell
│       └── TableCell
└── TableFooter
```

## Footer

Use the `TableFooter` component to add a footer to the table.

<!-- example:table-footer -->

```csharp
var invoices = new[]
{
    new { Invoice = "INV001", PaymentStatus = "Paid", TotalAmount = "$250.00", PaymentMethod = "Credit Card" },
    new { Invoice = "INV002", PaymentStatus = "Pending", TotalAmount = "$150.00", PaymentMethod = "PayPal" },
    new { Invoice = "INV003", PaymentStatus = "Unpaid", TotalAmount = "$350.00", PaymentMethod = "Bank Transfer" },
    new { Invoice = "INV004", PaymentStatus = "Paid", TotalAmount = "$450.00", PaymentMethod = "Credit Card" },
    new { Invoice = "INV005", PaymentStatus = "Paid", TotalAmount = "$550.00", PaymentMethod = "PayPal" },
    new { Invoice = "INV006", PaymentStatus = "Pending", TotalAmount = "$200.00", PaymentMethod = "Bank Transfer" },
    new { Invoice = "INV007", PaymentStatus = "Unpaid", TotalAmount = "$300.00", PaymentMethod = "Credit Card" },
};

return Ui.Table[
    Ui.TableCaption["A list of your recent invoices."],
    Ui.TableHeader[
        Ui.TableRow[
            Ui.TableHead.Class("w-[100px]")["Invoice"],
            Ui.TableHead["Status"],
            Ui.TableHead["Method"],
            Ui.TableHead.Class("text-right")["Amount"]
        ]
    ],
    Ui.TableBody[
        invoices.Take(3).Select(invoice => Ui.TableRow.Key(invoice.Invoice)[
            Ui.TableCell.Class("font-medium")[invoice.Invoice],
            Ui.TableCell[invoice.PaymentStatus],
            Ui.TableCell[invoice.PaymentMethod],
            Ui.TableCell.Class("text-right")[invoice.TotalAmount]
        ])
    ],
    Ui.TableFooter[
        Ui.TableRow[
            Ui.TableCell.ColSpan(3)["Total"],
            Ui.TableCell.Class("text-right")["$2,500.00"]
        ]
    ]
];
```

## Actions

A table showing actions for each row using a `DropdownMenu` component.

<!-- example:table-actions -->

```csharp
Ui.Table[
    Ui.TableHeader[
        Ui.TableRow[
            Ui.TableHead["Product"],
            Ui.TableHead["Price"],
            Ui.TableHead.Class("text-right")["Actions"]
        ]
    ],
    Ui.TableBody[
        Ui.TableRow[
            Ui.TableCell.Class("font-medium")["Wireless Mouse"],
            Ui.TableCell["$29.99"],
            Ui.TableCell.Class("text-right")[
                Ui.DropdownMenu[
                    Ui.DropdownMenuTrigger[
                        Ui.Button.Ghost.Icon.Class("size-8")[
                            Lucide.Ellipsis,
                            Span.Class("sr-only")["Open menu"]
                        ]
                    ],
                    Ui.DropdownMenuContent.Align(Ui.Align.End)[
                        Ui.DropdownMenuItem["Edit"],
                        Ui.DropdownMenuItem["Duplicate"],
                        Ui.DropdownMenuSeparator,
                        Ui.DropdownMenuItem.Destructive["Delete"]
                    ]
                ]
            ]
        ],
        Ui.TableRow[
            Ui.TableCell.Class("font-medium")["Mechanical Keyboard"],
            Ui.TableCell["$129.99"],
            Ui.TableCell.Class("text-right")[
                Ui.DropdownMenu[
                    Ui.DropdownMenuTrigger[
                        Ui.Button.Ghost.Icon.Class("size-8")[
                            Lucide.Ellipsis,
                            Span.Class("sr-only")["Open menu"]
                        ]
                    ],
                    Ui.DropdownMenuContent.Align(Ui.Align.End)[
                        Ui.DropdownMenuItem["Edit"],
                        Ui.DropdownMenuItem["Duplicate"],
                        Ui.DropdownMenuSeparator,
                        Ui.DropdownMenuItem.Destructive["Delete"]
                    ]
                ]
            ]
        ],
        Ui.TableRow[
            Ui.TableCell.Class("font-medium")["USB-C Hub"],
            Ui.TableCell["$49.99"],
            Ui.TableCell.Class("text-right")[
                Ui.DropdownMenu[
                    Ui.DropdownMenuTrigger[
                        Ui.Button.Ghost.Icon.Class("size-8")[
                            Lucide.Ellipsis,
                            Span.Class("sr-only")["Open menu"]
                        ]
                    ],
                    Ui.DropdownMenuContent.Align(Ui.Align.End)[
                        Ui.DropdownMenuItem["Edit"],
                        Ui.DropdownMenuItem["Duplicate"],
                        Ui.DropdownMenuSeparator,
                        Ui.DropdownMenuItem.Destructive["Delete"]
                    ]
                ]
            ]
        ]
    ]
]
```

## Data Table

You can use the `Table` component to build more complex data tables.

See the Data Table documentation for more information.

You can also see an example of a data table in the [Tasks](/examples/tasks) demo.

Sorting, paging and choosing rows are your app's: a component over these parts, written once.

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Table

shadcn's `Table`: a `<table>` in a box that scrolls sideways where it is too narrow.

### TableHeader

shadcn's `TableHeader`: a `<thead>`.

### TableBody

shadcn's `TableBody`: a `<tbody>`.

### TableFooter

shadcn's `TableFooter`: a `<tfoot>`.

### TableRow

shadcn's `TableRow`: a `<tr>`.

### TableHead

shadcn's `TableHead`: a `<th>`.

| Step | Takes | |
|---|---|---|
| `.ColSpan` | `int` | How many columns it spans. |
| `.RowSpan` | `int` | How many rows it spans. |

### TableCell

shadcn's `TableCell`: a `<td>`.

| Step | Takes | |
|---|---|---|
| `.ColSpan` | `int` | How many columns it spans. |
| `.RowSpan` | `int` | How many rows it spans. |

### TableCaption

shadcn's `TableCaption`: a `<caption>`.
