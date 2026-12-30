# Button

Displays a button or a component that looks like a button.

<!-- example:button-demo -->

```csharp
Div.Class("flex flex-wrap items-center gap-2 md:flex-row")[
    Ui.Button.Outline["Button"],
    Ui.Button.Outline.Icon.Aria("label", "Submit")[Lucide.ArrowUp]
]
```

## Usage

```csharp
Ui.Button.Outline["Button"]
```

## Size

Use `.Size` to change the size of the button.

<!-- example:button-size -->

```csharp
Div.Class("flex flex-col items-start gap-8 sm:flex-row")[
    Div.Class("flex items-start gap-2")[
        Ui.Button.Xs.Outline["Extra Small"],
        Ui.Button.IconXs.Outline.Aria("label", "Submit")[Lucide.ArrowUpRight]
    ],
    Div.Class("flex items-start gap-2")[
        Ui.Button.Sm.Outline["Small"],
        Ui.Button.IconSm.Outline.Aria("label", "Submit")[Lucide.ArrowUpRight]
    ],
    Div.Class("flex items-start gap-2")[
        Ui.Button.Outline["Default"],
        Ui.Button.Icon.Outline.Aria("label", "Submit")[Lucide.ArrowUpRight]
    ],
    Div.Class("flex items-start gap-2")[
        Ui.Button.Outline.Lg["Large"],
        Ui.Button.IconLg.Outline.Aria("label", "Submit")[Lucide.ArrowUpRight]
    ]
]
```

## Default

<!-- example:button-default -->

```csharp
Ui.Button["Button"]
```

## Outline

<!-- example:button-outline -->

```csharp
Ui.Button.Outline["Outline"]
```

## Secondary

<!-- example:button-secondary -->

```csharp
Ui.Button.Secondary["Secondary"]
```

## Ghost

<!-- example:button-ghost -->

```csharp
Ui.Button.Ghost["Ghost"]
```

## Destructive

<!-- example:button-destructive -->

```csharp
Ui.Button.Destructive["Destructive"]
```

## Link

<!-- example:button-link -->

```csharp
Ui.Button.Link["Link"]
```

## Icon

<!-- example:button-icon -->

```csharp
Ui.Button.Outline.Icon[Lucide.CircleFadingArrowUp]
```

## With Icon

<!-- example:button-with-icon -->

```csharp
Div.Class("flex gap-2")[
    Ui.Button.Outline[Lucide.GitBranch, " New Branch"],
    Ui.Button.Outline["Fork", Lucide.GitFork]
]
```

Before the words or after them: the button spaces an icon by where it stands.

## Rounded

Use the `rounded-full` class to make the button rounded.

<!-- example:button-rounded -->

```csharp
Div.Class("flex gap-2")[
    Ui.Button.Class("rounded-full")["Get Started"],
    Ui.Button.Outline.Icon.Class("rounded-full")[Lucide.ArrowUp]
]
```

## Spinner

Render a `Spinner` component inside the button to show a loading state.

<!-- example:button-spinner -->

```csharp
Div.Class("flex gap-2")[
    Ui.Button.Outline.Disabled()[Ui.Spinner, "Generating"],
    Ui.Button.Secondary.Disabled()["Downloading", Ui.Spinner]
]
```

A spinner is spaced as an icon is, by where it stands.

## Button Group

To create a button group, use the `ButtonGroup` component. See the [Button Group](button-group.md) documentation for more details.

<!-- example:button-group-demo -->

```csharp
private string ChosenLabel { get; set; } = "personal";

protected override Component? Render() =>
    Ui.ButtonGroup[
        Ui.ButtonGroup.Class("hidden sm:flex")[
            Ui.Button.Outline.Icon.Aria("label", "Go Back")[Lucide.ArrowLeft]
        ],
        Ui.ButtonGroup[
            Ui.Button.Outline["Archive"],
            Ui.Button.Outline["Report"]
        ],
        Ui.ButtonGroup[
            Ui.Button.Outline["Snooze"],
            Ui.DropdownMenu[
                Ui.DropdownMenuTrigger[Ui.Button.Outline.Icon.Aria("label", "More Options")[Lucide.Ellipsis]],
                Ui.DropdownMenuContent.Align(Ui.Align.End).Class("w-40")[
                    Ui.DropdownMenuGroup[
                        Ui.DropdownMenuItem[Lucide.MailCheck, "Mark as Read"],
                        Ui.DropdownMenuItem[Lucide.Archive, "Archive"]
                    ],
                    Ui.DropdownMenuSeparator,
                    Ui.DropdownMenuGroup[
                        Ui.DropdownMenuItem[Lucide.Clock, "Snooze"],
                        Ui.DropdownMenuItem[Lucide.CalendarPlus, "Add to Calendar"],
                        Ui.DropdownMenuItem[Lucide.ListFilter, "Add to List"],
                        Ui.DropdownMenuSub[
                            Ui.DropdownMenuSubTrigger[Lucide.Tag, "Label As..."],
                            Ui.DropdownMenuSubContent[
                                Ui.DropdownMenuRadioGroup.Bind(() => ChosenLabel)[
                                    Ui.DropdownMenuRadioItem.Value("personal")["Personal"],
                                    Ui.DropdownMenuRadioItem.Value("work")["Work"],
                                    Ui.DropdownMenuRadioItem.Value("other")["Other"]
                                ]
                            ]
                        ]
                    ],
                    Ui.DropdownMenuSeparator,
                    Ui.DropdownMenuGroup[
                        Ui.DropdownMenuItem.Destructive[Lucide.Trash2, "Trash"]
                    ]
                ]
            ]
        ]
    ];
```

## As Link

<!-- example:button-render -->

```csharp
Ui.Button.Secondary.Sm.Href("#")["Login"]
```

With an address it is a link: `Href` draws an `<a>` that looks as the button does, and assistive tech calls it a link. `Ui.Button.Outline.Href("/orders")["Orders"]`

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Button

What a reader presses: it does something, submits a form, or with an address goes somewhere.

The `Button` component is a wrapper around the `button` element that adds a variety of styles and functionality.

| Step | Takes | |
|---|---|---|
| `.Type` | `.Submit` `.Reset` | What pressing it does to the form it is in. |
| `.Disabled` | `bool` | Whether it is disabled, so the browser refuses the press. |
| `.Variant` | `.Default` `.Outline` `.Secondary` `.Ghost` `.Destructive` `.Link` | shadcn's `variant`; `default` when unset. |
| `.Size` | `.Xs` `.Sm` `.Lg` `.Icon` `.IconXs` `.IconSm` `.IconLg` | shadcn's `size`; `default` when unset. |
