# Dialog

A window overlaid on either the primary window or another dialog window, rendering the content underneath inert.

<!-- example:dialog-demo -->

```csharp
private readonly Answers _answers = new();

protected override Component? Render() =>
    Ui.Dialog[
        Ui.DialogTrigger[Ui.Button.Outline["Open Dialog"]],
        Ui.DialogContent.Class("sm:max-w-sm")[
            Form.Model(_answers).OnSubmit(_ => { }).Class("contents")[
                Ui.DialogHeader[
                    Ui.DialogTitle["Edit profile"],
                    Ui.DialogDescription["Make changes to your profile here. Click save when you're done."]
                ],
                Ui.FieldGroup[
                    Ui.Field[
                        Ui.Label.For("name-1")["Name"],
                        Ui.Input.Bind(() => _answers.Name).Id("name-1")
                    ],
                    Ui.Field[
                        Ui.Label.For("username-1")["Username"],
                        Ui.Input.Bind(() => _answers.Username).Id("username-1")
                    ]
                ],
                Ui.DialogFooter[
                    Ui.DialogClose[Ui.Button.Outline["Cancel"]],
                    Ui.Button.Submit["Save changes"]
                ]
            ]
        ]
    ];

private sealed class Answers
{
    public string Name { get; set; } = "Pedro Duarte";

    public string Username { get; set; } = "@peduarte";
}
```

## Usage

```csharp
Ui.Dialog[
    Ui.DialogTrigger["Open"],
    Ui.DialogContent[
        Ui.DialogHeader[
            Ui.DialogTitle["Are you absolutely sure?"],
            Ui.DialogDescription[
                "This action cannot be undone. This will permanently delete your account and remove your data from our servers."
            ]
        ]
    ]
]
```

## Composition

Use the following composition to build a `Dialog`:

```text
Dialog
├── DialogTrigger
└── DialogContent
    ├── DialogHeader
    │   ├── DialogTitle
    │   └── DialogDescription
    └── DialogFooter
```

## Custom Close Button

Replace the default close control with your own button.

<!-- example:dialog-close-button -->

```csharp
Ui.Dialog[
    Ui.DialogTrigger[Ui.Button.Outline["Share"]],
    Ui.DialogContent.Class("sm:max-w-md")[
        Ui.DialogHeader[
            Ui.DialogTitle["Share link"],
            Ui.DialogDescription["Anyone who has this link will be able to view this."]
        ],
        Div.Class("flex items-center gap-2")[
            Div.Class("grid flex-1 gap-2")[
                Ui.Label.For("link").Class("sr-only")["Link"],
                Ui.Input.Value("https://ui.shadcn.com/docs/installation").Id("link").ReadOnly()
            ]
        ],
        Ui.DialogFooter.Class("sm:justify-start")[
            Ui.DialogClose[Ui.Button["Close"]]
        ]
    ]
]
```

## No Close Button

Use `.ShowCloseButton(false)` to hide the close button.

<!-- example:dialog-no-close-button -->

```csharp
Ui.Dialog[
    Ui.DialogTrigger[Ui.Button.Outline["No Close Button"]],
    Ui.DialogContent.ShowCloseButton(false)[
        Ui.DialogHeader[
            Ui.DialogTitle["No Close Button"],
            Ui.DialogDescription["This dialog doesn't have a close button in the top-right corner."]
        ]
    ]
]
```

## Sticky Footer

Keep actions visible while the content scrolls.

<!-- example:dialog-sticky-footer -->

```csharp
Ui.Dialog[
    Ui.DialogTrigger[Ui.Button.Outline["Sticky Footer"]],
    Ui.DialogContent[
        Ui.DialogHeader[
            Ui.DialogTitle["Sticky Footer"],
            Ui.DialogDescription["This dialog has a sticky footer that stays visible while the content scrolls."]
        ],
        Div.Class("-mx-4 no-scrollbar max-h-[50vh] overflow-y-auto px-4")[
            Enumerable.Range(0, 10).Select(i => P.Key(i).Class("mb-4 leading-normal")[
                "Lorem ipsum dolor sit amet, consectetur adipiscing elit. Sed do eiusmod tempor incididunt ut labore et dolore magna aliqua. Ut enim ad minim veniam, quis nostrud exercitation ullamco laboris nisi ut aliquip ex ea commodo consequat. Duis aute irure dolor in reprehenderit in voluptate velit esse cillum dolore eu fugiat nulla pariatur. Excepteur sint occaecat cupidatat non proident, sunt in culpa qui officia deserunt mollit anim id est laborum."
            ])
        ],
        Ui.DialogFooter[
            Ui.DialogClose[Ui.Button.Outline["Close"]]
        ]
    ]
]
```

## Scrollable Content

Long content can scroll while the header stays in view.

<!-- example:dialog-scrollable-content -->

```csharp
Ui.Dialog[
    Ui.DialogTrigger[Ui.Button.Outline["Scrollable Content"]],
    Ui.DialogContent[
        Ui.DialogHeader[
            Ui.DialogTitle["Scrollable Content"],
            Ui.DialogDescription["This is a dialog with scrollable content."]
        ],
        Div.Class("-mx-4 no-scrollbar max-h-[50vh] overflow-y-auto px-4")[
            Enumerable.Range(0, 10).Select(i => P.Key(i).Class("mb-4 leading-normal")[
                "Lorem ipsum dolor sit amet, consectetur adipiscing elit. Sed do eiusmod tempor incididunt ut labore et dolore magna aliqua. Ut enim ad minim veniam, quis nostrud exercitation ullamco laboris nisi ut aliquip ex ea commodo consequat. Duis aute irure dolor in reprehenderit in voluptate velit esse cillum dolore eu fugiat nulla pariatur. Excepteur sint occaecat cupidatat non proident, sunt in culpa qui officia deserunt mollit anim id est laborum."
            ])
        ]
    ]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Dialog

shadcn's `Dialog`: a window over the page.

| Step | Takes | |
|---|---|---|
| `.Open` | `bool` | Whether it is open, where the page decides it. |
| `.OnClose` | `Callback` | Runs when it has closed: Escape, the cross, a press outside, a `Close` part. |
| `.OnOpenChange` | `Callback<bool>` | Runs as the reader opens and shuts it. With a trigger inside and `Open`, this is how the page knows it is open. |

### DialogTrigger

shadcn's `DialogTrigger`: what opens it: the button written inside, or a plain one around its words.

### DialogClose

shadcn's `DialogClose`: what closes the dialog it stands in: the button written inside, or a plain one around its words.

### DialogOverlay

shadcn's `DialogOverlay`.

### DialogContent

shadcn's `DialogContent`: the window of an overlay, with the dimmed page behind it. Written only to say something of it: its side, its size.

| Step | Takes | |
|---|---|---|
| `.ShowCloseButton` | `bool` | Whether it has a button that closes it. `true` when unset. |

### DialogHeader

shadcn's `DialogHeader`: a `<div>`.

### DialogFooter

shadcn's `DialogFooter`.

| Step | Takes | |
|---|---|---|
| `.ShowCloseButton` | `bool` | Whether it has a button that closes it. `false` when unset. |

### DialogTitle

shadcn's `DialogTitle`: a `<h2>`.

### DialogDescription

shadcn's `DialogDescription`: a `<p>`.
