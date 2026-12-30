# Input Group

Add addons, buttons, and helper content to inputs.

import { IconInfoCircle } from "@tabler/icons-react"

<!-- example:input-group-demo -->

```csharp
Ui.InputGroup.Class("max-w-xs")[
    Ui.InputGroupInput.Placeholder("Search..."),
    Ui.InputGroupAddon[Lucide.Search],
    Ui.InputGroupAddon.InlineEnd["12 results"]
]
```

## Usage

```csharp
Ui.InputGroup[
    Ui.InputGroupInput.Placeholder("Search..."),
    Ui.InputGroupAddon[Lucide.Search]
]
```

## Composition

Use the following composition to build an `InputGroup`:

```text
InputGroup
├── InputGroupInput or InputGroupTextarea
├── InputGroupAddon
├── InputGroupButton
└── InputGroupText
```

## Align

Use `.Align` on `InputGroupAddon` to position the addon relative to the input.

For proper focus management, `InputGroupAddon` should always be placed after
  `InputGroupInput` or `InputGroupTextarea` in the DOM. Use `.Align` to visually position the addon.

### inline-start

Use `.InlineStart` to position the addon at the start of the input. This is the default.

<!-- example:input-group-inline-start -->

```csharp
Ui.Field.Class("max-w-sm")[
    Ui.FieldLabel.For("inline-start-input")["Input"],
    Ui.InputGroup[
        Ui.InputGroupInput.Id("inline-start-input").Placeholder("Search..."),
        Ui.InputGroupAddon[Lucide.Search.Class("text-muted-foreground")]
    ],
    Ui.FieldDescription["Icon positioned at the start."]
]
```

### inline-end

Use `.InlineEnd` to position the addon at the end of the input.

<!-- example:input-group-inline-end -->

```csharp
Ui.Field.Class("max-w-sm")[
    Ui.FieldLabel.For("inline-end-input")["Input"],
    Ui.InputGroup[
        Ui.InputGroupInput.Id("inline-end-input").Type(InputType.Password).Placeholder("Enter password"),
        Ui.InputGroupAddon.InlineEnd[Lucide.EyeOff]
    ],
    Ui.FieldDescription["Icon positioned at the end."]
]
```

### block-start

Use `.BlockStart` to position the addon above the input.

<!-- example:input-group-block-start -->

```csharp
Ui.FieldGroup.Class("max-w-sm")[
    Ui.Field[
        Ui.FieldLabel.For("block-start-input")["Input"],
        Ui.InputGroup.Class("h-auto")[
            Ui.InputGroupInput.Id("block-start-input").Placeholder("Enter your name"),
            Ui.InputGroupAddon.BlockStart[
                Ui.InputGroupText["Full Name"]
            ]
        ],
        Ui.FieldDescription["Header positioned above the input."]
    ],
    Ui.Field[
        Ui.FieldLabel.For("block-start-textarea")["Textarea"],
        Ui.InputGroup[
            Ui.InputGroupTextarea.Id("block-start-textarea").Placeholder("console.log('Hello, world!');").Class("font-mono text-sm"),
            Ui.InputGroupAddon.BlockStart[
                Lucide.FileCode.Class("text-muted-foreground"),
                Ui.InputGroupText.Class("font-mono")["script.js"],
                Ui.InputGroupButton.IconXs.Class("ml-auto")[
                    Lucide.Copy,
                    Span.Class("sr-only")["Copy"]
                ]
            ]
        ],
        Ui.FieldDescription["Header positioned above the textarea."]
    ]
]
```

### block-end

Use `.BlockEnd` to position the addon below the input.

<!-- example:input-group-block-end -->

```csharp
Ui.FieldGroup.Class("max-w-sm")[
    Ui.Field[
        Ui.FieldLabel.For("block-end-input")["Input"],
        Ui.InputGroup.Class("h-auto")[
            Ui.InputGroupInput.Id("block-end-input").Placeholder("Enter amount"),
            Ui.InputGroupAddon.BlockEnd[
                Ui.InputGroupText["USD"]
            ]
        ],
        Ui.FieldDescription["Footer positioned below the input."]
    ],
    Ui.Field[
        Ui.FieldLabel.For("block-end-textarea")["Textarea"],
        Ui.InputGroup[
            Ui.InputGroupTextarea.Id("block-end-textarea").Placeholder("Write a comment..."),
            Ui.InputGroupAddon.BlockEnd[
                Ui.InputGroupText["0/280"],
                Ui.InputGroupButton.Default.Sm.Class("ml-auto")["Post"]
            ]
        ],
        Ui.FieldDescription["Footer positioned below the textarea."]
    ]
]
```

## Icon

<!-- example:input-group-icon -->

```csharp
Div.Class("grid w-full max-w-sm gap-6")[
    Ui.InputGroup[
        Ui.InputGroupInput.Placeholder("Search..."),
        Ui.InputGroupAddon[Lucide.Search]
    ],
    Ui.InputGroup[
        Ui.InputGroupInput.Type(InputType.Email).Placeholder("Enter your email"),
        Ui.InputGroupAddon[Lucide.Mail]
    ],
    Ui.InputGroup[
        Ui.InputGroupInput.Placeholder("Card number"),
        Ui.InputGroupAddon[Lucide.CreditCard],
        Ui.InputGroupAddon.InlineEnd[Lucide.Check]
    ],
    Ui.InputGroup[
        Ui.InputGroupInput.Placeholder("Card number"),
        Ui.InputGroupAddon.InlineEnd[Lucide.Star, Lucide.Info]
    ]
]
```

## Text

<!-- example:input-group-text -->

```csharp
Div.Class("grid w-full max-w-sm gap-6")[
    Ui.InputGroup[
        Ui.InputGroupAddon[
            Ui.InputGroupText["$"]
        ],
        Ui.InputGroupInput.Placeholder("0.00"),
        Ui.InputGroupAddon.InlineEnd[
            Ui.InputGroupText["USD"]
        ]
    ],
    Ui.InputGroup[
        Ui.InputGroupAddon[
            Ui.InputGroupText["https://"]
        ],
        Ui.InputGroupInput.Placeholder("example.com").Class("pl-0.5!"),
        Ui.InputGroupAddon.InlineEnd[
            Ui.InputGroupText[".com"]
        ]
    ],
    Ui.InputGroup[
        Ui.InputGroupInput.Placeholder("Enter your username"),
        Ui.InputGroupAddon.InlineEnd[
            Ui.InputGroupText["@company.com"]
        ]
    ],
    Ui.InputGroup[
        Ui.InputGroupTextarea.Placeholder("Enter your message"),
        Ui.InputGroupAddon.BlockEnd[
            Ui.InputGroupText.Class("text-xs text-muted-foreground")["120 characters left"]
        ]
    ]
]
```

## Button

<!-- example:input-group-button -->

```csharp
private bool IsCopied { get; set; }
private bool IsFavorite { get; set; }

protected override Component? Render() =>
    Div.Class("grid w-full max-w-sm gap-6")[
        Ui.InputGroup[
            Ui.InputGroupInput.Placeholder("https://x.com/shadcn").ReadOnly(),
            Ui.InputGroupAddon.InlineEnd[
                Ui.InputGroupButton.IconXs.Title("Copy").OnClick(async () =>
                {
                    await Navigator.Clipboard.WriteText("https://x.com/shadcn");
                    IsCopied = true;
                }).Aria("label", "Copy")[
                    IsCopied ? Lucide.Check : Lucide.Copy
                ]
            ]
        ],
        Ui.InputGroup.Class("[--radius:9999px]")[
            Ui.Popover[
                Ui.PopoverTrigger[
                    Ui.InputGroupAddon[
                        Ui.InputGroupButton.Secondary.IconXs[Lucide.Info]
                    ]
                ],
                Ui.PopoverContent.Align(Ui.Align.Start).Class("flex flex-col gap-1 rounded-xl text-sm")[
                    P.Class("font-medium")["Your connection is not secure."],
                    P["You should not enter any sensitive information on this site."]
                ]
            ],
            Ui.InputGroupAddon.Class("pl-1.5 text-muted-foreground")["https://"],
            Ui.InputGroupInput.Id("input-secure-19"),
            Ui.InputGroupAddon.InlineEnd[
                Ui.InputGroupButton.IconXs.OnClick(() => { IsFavorite = !IsFavorite; })[
                    Lucide.Star.Class("data-[favorite=true]:fill-blue-600 data-[favorite=true]:stroke-blue-600").Data("favorite", IsFavorite ? "true" : "false")
                ]
            ]
        ],
        Ui.InputGroup[
            Ui.InputGroupInput.Placeholder("Type to search..."),
            Ui.InputGroupAddon.InlineEnd[
                Ui.InputGroupButton.Secondary["Search"]
            ]
        ]
    ];
```

## Kbd

<!-- example:input-group-kbd -->

```csharp
Ui.InputGroup.Class("max-w-sm")[
    Ui.InputGroupInput.Placeholder("Search..."),
    Ui.InputGroupAddon[Lucide.Search.Class("text-muted-foreground")],
    Ui.InputGroupAddon.InlineEnd[
        Ui.Kbd["⌘K"]
    ]
]
```

## Dropdown

<!-- example:input-group-dropdown -->

```csharp
Div.Class("grid w-full max-w-sm gap-4")[
    Ui.InputGroup[
        Ui.InputGroupInput.Placeholder("Enter file name"),
        Ui.InputGroupAddon.InlineEnd[
            Ui.DropdownMenu[
                Ui.DropdownMenuTrigger[Ui.InputGroupButton.IconXs.Aria("label", "More")[Lucide.Ellipsis]],
                Ui.DropdownMenuContent.Align(Ui.Align.End).SideOffset(8).AlignOffset(-4)[
                    Ui.DropdownMenuGroup[
                        Ui.DropdownMenuItem["Settings"],
                        Ui.DropdownMenuItem["Copy path"],
                        Ui.DropdownMenuItem["Open location"]
                    ]
                ]
            ]
        ]
    ],
    Ui.InputGroup[
        Ui.InputGroupInput.Placeholder("Enter search query"),
        Ui.InputGroupAddon.InlineEnd[
            Ui.DropdownMenu[
                Ui.DropdownMenuTrigger[Ui.InputGroupButton.Class("pr-1.5! text-xs")["Search In... ", Lucide.ChevronDown.Class("size-3")]],
                Ui.DropdownMenuContent.Align(Ui.Align.End).SideOffset(8).AlignOffset(-4)[
                    Ui.DropdownMenuGroup[
                        Ui.DropdownMenuItem["Documentation"],
                        Ui.DropdownMenuItem["Blog Posts"],
                        Ui.DropdownMenuItem["Changelog"]
                    ]
                ]
            ]
        ]
    ]
]
```

## Spinner

<!-- example:input-group-spinner -->

```csharp
Div.Class("grid w-full max-w-sm gap-4")[
    Ui.InputGroup[
        Ui.InputGroupInput.Placeholder("Searching..."),
        Ui.InputGroupAddon.InlineEnd[Ui.Spinner]
    ],
    Ui.InputGroup[
        Ui.InputGroupInput.Placeholder("Processing..."),
        Ui.InputGroupAddon[Ui.Spinner]
    ],
    Ui.InputGroup[
        Ui.InputGroupInput.Placeholder("Saving changes..."),
        Ui.InputGroupAddon.InlineEnd[
            Ui.InputGroupText["Saving..."],
            Ui.Spinner
        ]
    ],
    Ui.InputGroup[
        Ui.InputGroupInput.Placeholder("Refreshing data..."),
        Ui.InputGroupAddon[Lucide.Loader.Class("animate-spin")],
        Ui.InputGroupAddon.InlineEnd[
            Ui.InputGroupText.Class("text-muted-foreground")["Please wait..."]
        ]
    ]
]
```

## Textarea

<!-- example:input-group-textarea -->

```csharp
Div.Class("grid w-full max-w-md gap-4")[
    Ui.InputGroup[
        Ui.InputGroupTextarea.Id("textarea-code-32").Placeholder("console.log('Hello, world!');").Class("min-h-[200px]"),
        Ui.InputGroupAddon.BlockEnd.Class("border-t")[
            Ui.InputGroupText["Line 1, Column 1"],
            Ui.InputGroupButton.Sm.Default.Class("ml-auto")["Run ", Lucide.CornerDownLeft]
        ],
        Ui.InputGroupAddon.BlockStart.Class("border-b")[
            Ui.InputGroupText.Class("font-mono font-medium")[Lucide.Braces, "script.js"],
            Ui.InputGroupButton.IconXs.Class("ml-auto")[Lucide.RefreshCw],
            Ui.InputGroupButton.IconXs[Lucide.Copy]
        ]
    ]
]
```

## Custom Input

Here's an example of a custom resizable textarea from a third-party library.

<!-- example:input-group-custom -->

```csharp
Div.Class("grid w-full max-w-sm gap-6")[
    Ui.InputGroup[
        Textarea.Of<string>().Class("flex field-sizing-content min-h-16 w-full resize-none rounded-md bg-transparent px-3 py-2.5 text-base transition-[color,box-shadow] outline-none md:text-sm").Placeholder("Autoresize textarea...").Data("slot", "input-group-control"),
        Ui.InputGroupAddon.BlockEnd[
            Ui.InputGroupButton.Sm.Default.Class("ml-auto")["Submit"]
        ]
    ]
]
```

An input of your own takes the group's frame and its focus when it says `.Data("slot", "input-group-control")`.

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### InputGroup

shadcn's `InputGroup`: a `<div>`.

The main component that wraps inputs and addons.

```csharp
Ui.InputGroup[Ui.InputGroupInput, Ui.InputGroupAddon]
```

### InputGroupAddon

shadcn's `InputGroupAddon`: a `<div>`.

Displays icons, text, buttons, or other content alongside inputs.

} title="Focus Navigation"> For proper focus navigation, the `InputGroupAddon` component should be placed after the input. Set `.Align` to position the addon.

```csharp
Ui.InputGroupAddon.InlineEnd[Lucide.Search]
```

**For `InputGroupInput`, use the `inline-start` or `inline-end` alignment. For `InputGroupTextarea`, use the `block-start` or `block-end` alignment.**

The `InputGroupAddon` component can have multiple `InputGroupButton` components and icons.

```csharp
Ui.InputGroupAddon[
    Ui.InputGroupButton["Button"],
    Ui.InputGroupButton["Button"]
]
```

| Step | Takes | |
|---|---|---|
| `.Align` | `.InlineEnd` `.BlockStart` `.BlockEnd` | shadcn's `align`; `inline-start` when unset. |

### InputGroupButton

shadcn's `InputGroupButton`: a small button inside a group. Ghost and `xs` unless a step says otherwise.

Displays buttons within input groups.

```csharp
(Component)([
    Ui.InputGroupButton["Button"],
    Ui.InputGroupButton.IconXs.Aria("label", "Copy")[Lucide.Copy]
])
```

| Step | Takes | |
|---|---|---|
| `.Variant` | `.Default` `.Outline` `.Secondary` `.Destructive` `.Link` | How it is drawn; as a ghost when unset, and `.Default` is the filled button. |
| `.Size` | `.Sm` `.IconXs` `.IconSm` | How large it is. |
| `.Type` | `.Submit` `.Reset` | What pressing it does to the form it is in. |
| `.Disabled` | `bool` | Whether it is disabled. |
| `.Title` | `string` | What the browser shows beside the pointer over it. |
| `.OnClick` | `Callback` | Runs when it is pressed. |

### InputGroupText

shadcn's `InputGroupText`: a `<span>`.

### InputGroupInput

shadcn's `InputGroupInput`: the input of a group, which draws the frame for it. It binds as `UiInput` does.

Replacement for `Input` when building input groups.

```csharp
Ui.InputGroup[
    Ui.InputGroupInput.Placeholder("Enter text..."),
    Ui.InputGroupAddon[Lucide.Search]
]
```

| Step | Takes | |
|---|---|---|
| `.Placeholder` | `string` | Shown while it is empty. |
| `.ReadOnly` | `bool` | Whether it is shown and can't be changed. |
| `.Required` | `bool` | Whether the browser asks for it before it submits. |
| `.Autofocus` | `bool` | Whether it takes the focus as it arrives. |
| `.MaxLength` | `int` | The most characters it takes. |
| `.Pattern` | `string` | The regular expression the browser holds what is typed against, before it submits. |
| `.Autocomplete` | `string` | What the browser may fill it with. |
| `.Type` | `InputType` | What it is for: an e-mail address, a password, a file. |
| `.Live` | `bool` | In a bound field: writes the member as the reader types. |
| `.Blur` | `bool` | In a bound field: writes the member as the reader leaves it. |
| `.Disabled` | `bool` | Whether it takes no input. |
| `.Name` | `string` | What it is posted under, in a form of the browser's own. |
| `.Bind` | `Expression<Func<T>>` | The member it reads and writes. |
| `.Validate` | `Validator<T>` | A rule for the member, run when its value arrives. |
| `.AfterBind` | `Callback<T>` | Runs after the member was written. |
| `.Value` | `T` | What it holds, where the page keeps it. |
| `.OnChange` | `Callback<T>` | Runs with the new value, where the page keeps it. |

### InputGroupTextarea

shadcn's `InputGroupTextarea`: the textarea of a group, which draws the frame for it. It binds as `UiTextarea` does.

Replacement for `Textarea` when building input groups.

```csharp
Ui.InputGroup[
    Ui.InputGroupTextarea.Placeholder("Enter message..."),
    Ui.InputGroupAddon.BlockEnd[
        Ui.InputGroupButton["Send"]
    ]
]
```

| Step | Takes | |
|---|---|---|
| `.Placeholder` | `string` | Shown while it is empty. |
| `.Rows` | `int` | How many lines it shows. |
| `.ReadOnly` | `bool` | Whether it is shown and can't be changed. |
| `.Autofocus` | `bool` | Whether it takes the focus as it arrives. |
| `.MaxLength` | `int` | The most characters it takes. |
| `.Live` | `bool` | In a bound field: writes the member as the reader types. |
| `.Blur` | `bool` | In a bound field: writes the member as the reader leaves it. |
| `.Disabled` | `bool` | Whether it takes no input. |
| `.Name` | `string` | What it is posted under, in a form of the browser's own. |
| `.Bind` | `Expression<Func<T>>` | The member it reads and writes. |
| `.Validate` | `Validator<T>` | A rule for the member, run when its value arrives. |
| `.AfterBind` | `Callback<T>` | Runs after the member was written. |
| `.Value` | `T` | What it holds, where the page keeps it. |
| `.OnChange` | `Callback<T>` | Runs with the new value, where the page keeps it. |
