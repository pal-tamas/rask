# Rask.Ui

shadcn/ui's components in C#: the same parts, names, look and examples, drawn on the server or in the browser.

```csharp
Ui.Card[
    Ui.CardHeader[Ui.CardTitle["Delivery"], Ui.CardDescription["Where the parcel goes."]],
    Ui.CardFooter[Ui.Button.Outline["Cancel"], Ui.Button[Lucide.Check, "Save"]]
]
```

## Installation

The package is `Rask.Ui`. Its look is one import of the app's stylesheet: nova, which these pages show, or vega, the roomier of the two.

## How it is written

A part is a step off `Ui`, called as shadcn calls it: `<Button variant="outline" size="sm">` is `Ui.Button.Outline.Sm`. What stands inside a part stands between its brackets. A part with nothing said is shadcn's default. Icons are Lucide's, written where they stand.

## Colours

The app sets shadcn's variables, `--primary`, `--muted`, `--radius` and the rest, in its stylesheet; under `.dark` it sets those of the dark. A class at a call site wins over the part's own.

## What stays the app's

The kit holds shadcn's components and nothing else. What an app repeats, a list with its search and its pages or a row's menu, is a component of the app's own, built of these.
