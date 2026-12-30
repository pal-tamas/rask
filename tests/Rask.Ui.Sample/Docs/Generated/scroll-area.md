# Scroll Area

Augments native scroll functionality for custom, cross-browser styling.

<!-- example:scroll-area-demo -->

```csharp
var tags = Enumerable.Range(0, 50).Select(i => $"v1.2.0-beta.{50 - i}").ToArray();

return Ui.ScrollArea.Class("h-72 w-48 rounded-md border")[
    Div.Class("p-4")[
        H4.Class("mb-4 text-sm leading-none font-medium")["Tags"],
        tags.Select(tag => (Component)([
            Div.Class("text-sm")[tag],
            Ui.Separator.Class("my-2")
        ]))
    ]
];
```

## Usage

```csharp
Ui.ScrollArea.Class("h-[200px] w-[350px] rounded-md border p-4")["Your scrollable content here."]
```

The bars are the browser's own, so the wheel, touch and the keyboard are too. Give it a size with a class: `h-72 w-48`.

## Composition

Use the following composition to build a `ScrollArea`:

```text
ScrollArea
└── ScrollBar
```

## Horizontal

Use `ScrollBar` with `.Horizontal` for horizontal scrolling.

<!-- example:scroll-area-horizontal-demo -->

```csharp
var works = new[]
{
    new { Artist = "Ornella Binni", Art = "/img/picture.svg" },
    new { Artist = "Tom Byrom", Art = "/img/picture.svg" },
    new { Artist = "Vladimir Malyavko", Art = "/img/picture.svg" },
};

return Ui.ScrollArea.Class("w-96 rounded-md border whitespace-nowrap")[
    Div.Class("flex w-max space-x-4 p-4")[
        works.Select(artwork => Figure.Key(artwork.Artist).Class("shrink-0")[
            Div.Class("overflow-hidden rounded-md")[
                Img.Src(artwork.Art).Alt($"Photo by {artwork.Artist}").Class("aspect-[3/4] h-fit w-fit object-cover").Width(300).Height(400)
            ],
            Figcaption.Class("pt-2 text-xs text-muted-foreground")[
                "Photo by",
                " ",
                Span.Class("font-semibold text-foreground")[artwork.Artist]
            ]
        ])
    ]
];
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### ScrollArea

shadcn's `ScrollArea`: a box whose content scrolls inside it, whichever way it runs over, with thin bars.
