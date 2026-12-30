# Separator

Visually or semantically separates content.

<!-- example:separator-demo -->

```csharp
Div.Class("flex max-w-sm flex-col gap-4 text-sm")[
    Div.Class("flex flex-col gap-1.5")[
        Div.Class("leading-none font-medium")["shadcn/ui"],
        Div.Class("text-muted-foreground")["The Foundation for your Design System"]
    ],
    Ui.Separator,
    Div["A set of beautifully designed components that you can customize, extend, and build on."]
]
```

## Usage

```csharp
Ui.Separator
```

## Vertical

Use `.Vertical` for a vertical separator.

<!-- example:separator-vertical -->

```csharp
Div.Class("flex h-5 items-center gap-4 text-sm")[
    Div["Blog"],
    Ui.Separator.Vertical,
    Div["Docs"],
    Ui.Separator.Vertical,
    Div["Source"]
]
```

## Menu

Vertical separators between menu items with descriptions.

<!-- example:separator-menu -->

```csharp
Div.Class("flex items-center gap-2 text-sm md:gap-4")[
    Div.Class("flex flex-col gap-1")[
        Span.Class("font-medium")["Settings"],
        Span.Class("text-xs text-muted-foreground")["Manage preferences"]
    ],
    Ui.Separator.Vertical,
    Div.Class("flex flex-col gap-1")[
        Span.Class("font-medium")["Account"],
        Span.Class("text-xs text-muted-foreground")["Profile & security"]
    ],
    Ui.Separator.Vertical.Class("hidden md:block"),
    Div.Class("hidden flex-col gap-1 md:flex")[
        Span.Class("font-medium")["Help"],
        Span.Class("text-xs text-muted-foreground")["Support & docs"]
    ]
]
```

## List

Horizontal separators between list items.

<!-- example:separator-list -->

```csharp
Div.Class("flex w-full max-w-sm flex-col gap-2 text-sm")[
    Dl.Class("flex items-center justify-between")[
        Dt["Item 1"],
        Dd.Class("text-muted-foreground")["Value 1"]
    ],
    Ui.Separator,
    Dl.Class("flex items-center justify-between")[
        Dt["Item 2"],
        Dd.Class("text-muted-foreground")["Value 2"]
    ],
    Ui.Separator,
    Dl.Class("flex items-center justify-between")[
        Dt["Item 3"],
        Dd.Class("text-muted-foreground")["Value 3"]
    ]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Separator

shadcn's `Separator`: a `<div>`.

| Step | Takes | |
|---|---|---|
| `.Orientation` | `.Vertical` | shadcn's `orientation`; `horizontal` when unset. |
