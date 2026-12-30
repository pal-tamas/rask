# Skeleton

Use to show a placeholder while content is loading.

<!-- example:skeleton-demo -->

```csharp
Div.Class("flex items-center gap-4")[
    Ui.Skeleton.Class("h-12 w-12 rounded-full"),
    Div.Class("space-y-2")[
        Ui.Skeleton.Class("h-4 w-[250px]"),
        Ui.Skeleton.Class("h-4 w-[200px]")
    ]
]
```

## Usage

```csharp
Ui.Skeleton.Class("h-[20px] w-[100px] rounded-full")
```

## Avatar

<!-- example:skeleton-avatar -->

```csharp
Div.Class("flex w-fit items-center gap-4")[
    Ui.Skeleton.Class("size-10 shrink-0 rounded-full"),
    Div.Class("grid gap-2")[
        Ui.Skeleton.Class("h-4 w-[150px]"),
        Ui.Skeleton.Class("h-4 w-[100px]")
    ]
]
```

## Card

<!-- example:skeleton-card min-h-80 -->

```csharp
Ui.Card.Class("w-full max-w-xs")[
    Ui.CardHeader[Ui.Skeleton.Class("h-4 w-2/3"), Ui.Skeleton.Class("h-4 w-1/2")],
    Ui.CardContent[Ui.Skeleton.Class("aspect-video w-full")]
]
```

## Text

<!-- example:skeleton-text -->

```csharp
Div.Class("flex w-full max-w-xs flex-col gap-2")[
    Ui.Skeleton.Class("h-4 w-full"),
    Ui.Skeleton.Class("h-4 w-full"),
    Ui.Skeleton.Class("h-4 w-3/4")
]
```

## Form

<!-- example:skeleton-form -->

```csharp
Div.Class("flex w-full max-w-xs flex-col gap-7")[
    Div.Class("flex flex-col gap-3")[Ui.Skeleton.Class("h-4 w-20"), Ui.Skeleton.Class("h-8 w-full")],
    Div.Class("flex flex-col gap-3")[Ui.Skeleton.Class("h-4 w-24"), Ui.Skeleton.Class("h-8 w-full")],
    Ui.Skeleton.Class("h-8 w-24")
]
```

## Table

<!-- example:skeleton-table -->

```csharp
Div.Class("flex w-full max-w-sm flex-col gap-2")[
    Enumerable.Range(0, 5).Select(i => Div.Key(i).Class("flex gap-4")[Ui.Skeleton.Class("h-4 flex-1"), Ui.Skeleton.Class("h-4 w-24"), Ui.Skeleton.Class("h-4 w-20")])
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Skeleton

shadcn's `Skeleton`: a `<div>`.
