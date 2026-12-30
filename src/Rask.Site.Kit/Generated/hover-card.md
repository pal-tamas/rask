# Hover Card

For sighted users to preview content available behind a link.

<!-- example:hover-card-demo min-h-80 -->

```csharp
Ui.HoverCard[
    Ui.HoverCardTrigger.Delay(10).CloseDelay(100)[Ui.Button.Link["Hover Here"]],
    Ui.HoverCardContent.Class("flex w-64 flex-col gap-0.5")[
        Div.Class("font-semibold")["@nextjs"],
        Div["The React Framework – created and maintained by @vercel."],
        Div.Class("mt-1 text-xs text-muted-foreground")["Joined December 2021"]
    ]
]
```

## Usage

```csharp
Ui.HoverCard[
    Ui.HoverCardTrigger["Hover"],
    Ui.HoverCardContent["The React Framework – created and maintained by @vercel."]
]
```

A finger opens none: what the card says has to be on the page the link goes to.

## Composition

Use the following composition to build a `HoverCard`:

```text
HoverCard
├── HoverCardTrigger
└── HoverCardContent
```

## Trigger Delays

Use `delay` and `closeDelay` on the trigger to control when the card opens and
closes.

```csharp
Ui.HoverCard[
    Ui.HoverCardTrigger.Delay(100).CloseDelay(200)["Hover"],
    Ui.HoverCardContent["Content"]
]
```

## Positioning

Use the `side` and `.Align` on `HoverCardContent` to control placement.

```csharp
Ui.HoverCard[
    Ui.HoverCardTrigger["Hover"],
    Ui.HoverCardContent.Side(Ui.Side.Top).Align(Ui.Align.Start)["Content"]
]
```

## Basic

<!-- example:hover-card-demo min-h-80 -->

```csharp
Ui.HoverCard[
    Ui.HoverCardTrigger.Delay(10).CloseDelay(100)[Ui.Button.Link["Hover Here"]],
    Ui.HoverCardContent.Class("flex w-64 flex-col gap-0.5")[
        Div.Class("font-semibold")["@nextjs"],
        Div["The React Framework – created and maintained by @vercel."],
        Div.Class("mt-1 text-xs text-muted-foreground")["Joined December 2021"]
    ]
]
```

## Sides

<!-- example:hover-card-sides min-h-[22rem] -->

```csharp
string[] HOVER_CARD_SIDES = ["left", "top", "bottom", "right"];

return Div.Class("flex flex-wrap justify-center gap-2")[
    HOVER_CARD_SIDES.Select(side => Ui.HoverCard.Key(side)[
        Ui.HoverCardTrigger.Delay(100).CloseDelay(100)[Ui.Button.Outline.Class("capitalize")[side]],
        Ui.HoverCardContent.Side(side switch { "left" => Ui.Side.Left, "top" => Ui.Side.Top, "right" => Ui.Side.Right, _ => Ui.Side.Bottom })[
            Div.Class("flex flex-col gap-1")[
                H4.Class("font-medium")["Hover Card"],
                P["This hover card appears on the ", side, " side of the trigger."]
            ]
        ]
    ])
];
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### HoverCard

shadcn's `HoverCard`: a look at what a link leads to, while the pointer rests on it or the keyboard is on it.

### HoverCardTrigger

shadcn's `HoverCardTrigger`: the link or button written inside, or its words.

| Step | Takes | |
|---|---|---|
| `.Delay` | `int` | How long the pointer rests on it before the card opens, in milliseconds; 600 when unset. |
| `.CloseDelay` | `int` | How long the card stays once the pointer has left, in milliseconds; 300 when unset. |

### HoverCardContent

shadcn's `HoverCardContent`: what is shown beside the trigger.

| Step | Takes | |
|---|---|---|
| `.Side` | `.Top` `.Right` `.Bottom` `.Left` | The side of what opened it that it opens on. `bottom` when unset. |
| `.SideOffset` | `int` | How many pixels it keeps from what opened it. `4` when unset. |
| `.Align` | `.Start` `.Center` `.End` | Which edge of what opened it that it lines up with. `center` when unset. |
| `.AlignOffset` | `int` | How many pixels it is moved along what opened it. `4` when unset. |
