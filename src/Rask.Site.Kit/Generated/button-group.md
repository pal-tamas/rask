# Button Group

A container that groups related buttons together with consistent styling.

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

## Usage

```csharp
Ui.ButtonGroup[
    Ui.Button["Button 1"],
    Ui.Button["Button 2"]
]
```

## Composition

Use the following composition to build a `ButtonGroup`:

```text
ButtonGroup
├── Button or Input
├── ButtonGroupSeparator
└── ButtonGroupText
```

## Accessibility

- The `ButtonGroup` component has the `role` attribute set to `group`.
- Use Tab to navigate between the buttons in the group.
- Use `aria-label` or `aria-labelledby` to label the button group.

```csharp
Ui.ButtonGroup.Aria("label", "Button group")[
    Ui.Button["Button 1"],
    Ui.Button["Button 2"]
]
```

## ButtonGroup vs ToggleGroup

- Use the `ButtonGroup` component when you want to group buttons that perform an action.
- Use the `ToggleGroup` component when you want to group buttons that toggle a state.

## Orientation

Set `.Orientation` to change the button group layout.

<!-- example:button-group-orientation -->

```csharp
Ui.ButtonGroup.Vertical.Class("h-fit").Aria("label", "Media controls")[
    Ui.Button.Outline.Icon[Lucide.Plus],
    Ui.Button.Outline.Icon[Lucide.Minus]
]
```

## Size

<!-- example:button-group-size -->

```csharp
Div.Class("flex flex-col items-start gap-8")[
    Ui.ButtonGroup[
        Ui.Button.Outline.Sm["Small"],
        Ui.Button.Outline.Sm["Button"],
        Ui.Button.Outline.Sm["Group"],
        Ui.Button.Outline.IconSm[Lucide.Plus]
    ],
    Ui.ButtonGroup[
        Ui.Button.Outline["Default"],
        Ui.Button.Outline["Button"],
        Ui.Button.Outline["Group"],
        Ui.Button.Outline.Icon[Lucide.Plus]
    ],
    Ui.ButtonGroup[
        Ui.Button.Outline.Lg["Large"],
        Ui.Button.Outline.Lg["Button"],
        Ui.Button.Outline.Lg["Group"],
        Ui.Button.Outline.IconLg[Lucide.Plus]
    ]
]
```

Each button says its own size.

## Nested

Nest `ButtonGroup` components to create button groups with spacing.

<!-- example:button-group-nested -->

```csharp
Ui.ButtonGroup[
    Ui.ButtonGroup[
        Ui.Button.Outline.Icon[Lucide.Plus]
    ],
    Ui.ButtonGroup[
        Ui.InputGroup[
            Ui.InputGroupInput.Placeholder("Send a message..."),
            Ui.Tooltip[
                Ui.TooltipTrigger[Ui.InputGroupAddon.InlineEnd[Lucide.AudioLines]],
                Ui.TooltipContent["Voice Mode"]
            ]
        ]
    ]
]
```

## Separator

The `ButtonGroupSeparator` component visually divides buttons within a group.

Buttons with variant `outline` do not need a separator since they have a border. For other variants, a separator is recommended to improve the visual hierarchy.

<!-- example:button-group-separator -->

```csharp
Ui.ButtonGroup[
    Ui.Button.Secondary.Sm["Copy"],
    Ui.ButtonGroupSeparator,
    Ui.Button.Secondary.Sm["Paste"]
]
```

## Split

Create a split button group by adding two buttons separated by a `ButtonGroupSeparator`.

<!-- example:button-group-split -->

```csharp
Ui.ButtonGroup[
    Ui.Button.Secondary["Button"],
    Ui.ButtonGroupSeparator,
    Ui.Button.Icon.Secondary[Lucide.Plus]
]
```

## Input

Wrap an `Input` component with buttons.

<!-- example:button-group-input -->

```csharp
Ui.ButtonGroup[
    Ui.Input.Placeholder("Search..."),
    Ui.Button.Outline.Aria("label", "Search")[Lucide.Search]
]
```

## Input Group

Wrap an `InputGroup` component to create complex input layouts.

<!-- example:button-group-input-group -->

```csharp
private bool VoiceEnabled { get; set; }

protected override Component? Render() =>
    Ui.ButtonGroup.Class("[--radius:9999rem]")[
        Ui.ButtonGroup[
            Ui.Button.Outline.Icon[Lucide.Plus]
        ],
        Ui.ButtonGroup[
            Ui.InputGroup[
                Ui.InputGroupInput.Placeholder((VoiceEnabled ? "Record and send audio..." : "Send a message...")).Disabled(VoiceEnabled),
                Ui.InputGroupAddon.InlineEnd[
                    Ui.Tooltip[
                        Ui.TooltipTrigger[
                            Ui.InputGroupButton.IconXs.OnClick(() => { VoiceEnabled = !VoiceEnabled; }).Class("data-[active=true]:bg-orange-100 data-[active=true]:text-orange-700 dark:data-[active=true]:bg-orange-800 dark:data-[active=true]:text-orange-100").Data("active", VoiceEnabled ? "true" : "false").Aria("pressed", VoiceEnabled ? "true" : "false")[
                                Lucide.AudioLines
                            ]
                        ],
                        Ui.TooltipContent["Voice Mode"]
                    ]
                ]
            ]
        ]
    ];
```

## Dropdown Menu

Create a split button group with a `DropdownMenu` component.

<!-- example:button-group-dropdown -->

```csharp
Ui.ButtonGroup[
    Ui.Button.Outline["Follow"],
    Ui.DropdownMenu[
        Ui.DropdownMenuTrigger[Ui.Button.Outline.Class("pl-2!")[Lucide.ChevronDown]],
        Ui.DropdownMenuContent.Align(Ui.Align.End).Class("w-44")[
            Ui.DropdownMenuGroup[
                Ui.DropdownMenuItem[Lucide.VolumeOff, "Mute Conversation"],
                Ui.DropdownMenuItem[Lucide.Check, "Mark as Read"],
                Ui.DropdownMenuItem[Lucide.AlertTriangle, "Report Conversation"],
                Ui.DropdownMenuItem[Lucide.UserRoundX, "Block User"],
                Ui.DropdownMenuItem[Lucide.Share, "Share Conversation"],
                Ui.DropdownMenuItem[Lucide.Copy, "Copy Conversation"]
            ],
            Ui.DropdownMenuSeparator,
            Ui.DropdownMenuGroup[
                Ui.DropdownMenuItem.Destructive[Lucide.Trash, "Delete Conversation"]
            ]
        ]
    ]
]
```

## Select

Pair with a `Select` component.

<!-- example:button-group-select -->

```csharp
private string Currency { get; set; } = "$";

protected override Component? Render()
{
    var CURRENCIES = new[]
    {
        new { Label = "US Dollar", Value = "$" },
        new { Label = "Euro", Value = "€" },
        new { Label = "British Pound", Value = "£" },
    };

    return Ui.ButtonGroup[
        Ui.ButtonGroup[
            Ui.Select.Bind(() => Currency)[
                Ui.SelectTrigger.Class("font-mono")[Currency],
                Ui.SelectContent.AlignItemWithTrigger(false).Align(Ui.Align.Start)[
                    Ui.SelectGroup[
                        CURRENCIES.Select(item => Ui.SelectItem.Key(item.Value).Value(item.Value)[
                            item.Value,
                            " ",
                            Span.Class("text-muted-foreground")[item.Label]
                        ])
                    ]
                ]
            ],
            Ui.Input.Placeholder("10.00").Pattern("[0-9]*")
        ],
        Ui.ButtonGroup[
            Ui.Button.Icon.Outline.Aria("label", "Send")[Lucide.ArrowRight]
        ]
    ];
}
```

## Popover

Use with a `Popover` component.

<!-- example:button-group-popover -->

```csharp
Ui.ButtonGroup[
    Ui.Button.Outline[Lucide.Bot, " Copilot"],
    Ui.Popover[
        Ui.PopoverTrigger[Ui.Button.Outline.Icon.Aria("label", "Open Popover")[Lucide.ChevronDown]],
        Ui.PopoverContent.Align(Ui.Align.End).Class("rounded-xl text-sm")[
            Ui.PopoverHeader[
                Ui.PopoverTitle["Start a new task with Copilot"],
                Ui.PopoverDescription["Describe your task in natural language."]
            ],
            Ui.Field[
                Ui.FieldLabel.For("task").Class("sr-only")["Task Description"],
                Ui.Textarea.Id("task").Placeholder("I need to...").Class("resize-none"),
                Ui.FieldDescription["Copilot will open a pull request for review."]
            ]
        ]
    ]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### ButtonGroup

Buttons that belong together, drawn as one.

The `ButtonGroup` component is a container that groups related buttons together with consistent styling.

```csharp
Ui.ButtonGroup[
    Ui.Button["Button 1"],
    Ui.Button["Button 2"]
]
```

Nest multiple button groups to create complex layouts with spacing. See the [nested](#nested) example for more details.

```csharp
Ui.ButtonGroup[Ui.ButtonGroup, Ui.ButtonGroup]
```

| Step | Takes | |
|---|---|---|
| `.Orientation` | `.Vertical` | shadcn's `orientation`; `horizontal` when unset. |

### ButtonGroupText

shadcn's `ButtonGroupText`: a `<div>`.

Use this component to display text within a button group.

```csharp
Ui.ButtonGroup[
    Ui.ButtonGroupText["Text"],
    Ui.Button["Button"]
]
```

```csharp
Ui.ButtonGroup[
    Ui.ButtonGroupText[Ui.Label.For("name")["Text"]],
    Ui.Input.Placeholder("Type something here...").Id("name")
]
```

### ButtonGroupSeparator

shadcn's `ButtonGroupSeparator`: a `<div>`.

The `ButtonGroupSeparator` component visually divides buttons within a group.

```csharp
Ui.ButtonGroup[
    Ui.Button["Button 1"],
    Ui.ButtonGroupSeparator,
    Ui.Button["Button 2"]
]
```

| Step | Takes | |
|---|---|---|
| `.Orientation` | `.Horizontal` | shadcn's `orientation`; `vertical` when unset. |
