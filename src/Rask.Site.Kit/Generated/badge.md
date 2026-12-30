# Badge

Displays a badge or a component that looks like a badge.

<!-- example:badge-demo -->

```csharp
Div.Class("flex w-full flex-wrap justify-center gap-2")[
    Ui.Badge["Badge"],
    Ui.Badge.Secondary["Secondary"],
    Ui.Badge.Destructive["Destructive"],
    Ui.Badge.Outline["Outline"]
]
```

## Usage

```csharp
Ui.Badge.Outline["Badge"]
```

## Variants

Use `.Variant` to change the variant of the badge.

<!-- example:badge-variants -->

```csharp
Div.Class("flex flex-wrap gap-2")[
    Ui.Badge["Default"],
    Ui.Badge.Secondary["Secondary"],
    Ui.Badge.Destructive["Destructive"],
    Ui.Badge.Outline["Outline"],
    Ui.Badge.Ghost["Ghost"]
]
```

## With Icon

You can render an icon inside the badge.

<!-- example:badge-icon -->

```csharp
Div.Class("flex flex-wrap gap-2")[
    Ui.Badge.Secondary[Lucide.BadgeCheck, "Verified"],
    Ui.Badge.Outline["Bookmark", Lucide.Bookmark]
]
```

Before the words or after them: the badge spaces an icon by where it stands.

## With Spinner

You can render a spinner inside the badge.

<!-- example:badge-spinner -->

```csharp
Div.Class("flex flex-wrap gap-2")[
    Ui.Badge.Destructive[Ui.Spinner, "Deleting"],
    Ui.Badge.Secondary["Generating", Ui.Spinner]
]
```

## Link

<!-- example:badge-link -->

```csharp
Ui.Badge.Href("#link")["Open Link ", Lucide.ArrowUpRight]
```

With an address it is a link. `Ui.Badge.Href("/orders")["3 open orders"]`

## Custom Colors

You can customize the colors of a badge by adding custom classes such as `bg-green-50 dark:bg-green-800` to the `Badge` component.

<!-- example:badge-colors -->

```csharp
Div.Class("flex flex-wrap gap-2")[
    Ui.Badge.Class("bg-blue-50 text-blue-700 dark:bg-blue-950 dark:text-blue-300")["Blue"],
    Ui.Badge.Class("bg-green-50 text-green-700 dark:bg-green-950 dark:text-green-300")["Green"],
    Ui.Badge.Class("bg-sky-50 text-sky-700 dark:bg-sky-950 dark:text-sky-300")["Sky"],
    Ui.Badge.Class("bg-purple-50 text-purple-700 dark:bg-purple-950 dark:text-purple-300")["Purple"],
    Ui.Badge.Class("bg-red-50 text-red-700 dark:bg-red-950 dark:text-red-300")["Red"]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Badge

A word or a number that marks something: a status, a count, a category.

The `Badge` component displays a badge or a component that looks like a badge.

| Step | Takes | |
|---|---|---|
| `.Variant` | `.Secondary` `.Destructive` `.Outline` `.Ghost` `.Link` | shadcn's `variant`; `default` when unset. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |
