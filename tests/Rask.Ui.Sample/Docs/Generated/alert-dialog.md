# Alert Dialog

A modal dialog that interrupts the user with important content and expects a response.

<!-- example:alert-dialog-demo -->

```csharp
Ui.AlertDialog[
    Ui.AlertDialogTrigger[Ui.Button.Outline["Show Dialog"]],
    Ui.AlertDialogContent[
        Ui.AlertDialogHeader[
            Ui.AlertDialogTitle["Are you absolutely sure?"],
            Ui.AlertDialogDescription["This action cannot be undone. This will permanently delete your account from our servers."]
        ],
        Ui.AlertDialogFooter[
            Ui.AlertDialogCancel["Cancel"],
            Ui.AlertDialogAction["Continue"]
        ]
    ]
]
```

## Usage

```csharp
Ui.AlertDialog[
    Ui.AlertDialogTrigger[Ui.Button.Outline["Show Dialog"]],
    Ui.AlertDialogContent[
        Ui.AlertDialogHeader[
            Ui.AlertDialogTitle["Are you absolutely sure?"],
            Ui.AlertDialogDescription["This action cannot be undone. This will permanently delete your account from our servers."]
        ],
        Ui.AlertDialogFooter[
            Ui.AlertDialogCancel["Cancel"],
            Ui.AlertDialogAction["Continue"]
        ]
    ]
]
```

## Composition

Use the following composition to build an `AlertDialog`:

```text
AlertDialog
├── AlertDialogTrigger
└── AlertDialogContent
    ├── AlertDialogHeader
    │   ├── AlertDialogMedia
    │   ├── AlertDialogTitle
    │   └── AlertDialogDescription
    └── AlertDialogFooter
        ├── AlertDialogCancel
        └── AlertDialogAction
```

## Basic

A basic alert dialog with a title, description, and cancel and continue buttons.

<!-- example:alert-dialog-basic -->

```csharp
Ui.AlertDialog[
    Ui.AlertDialogTrigger[Ui.Button.Outline["Show Dialog"]],
    Ui.AlertDialogContent[
        Ui.AlertDialogHeader[
            Ui.AlertDialogTitle["Are you absolutely sure?"],
            Ui.AlertDialogDescription[
                "This action cannot be undone. This will permanently delete your account and remove your data from our servers."
            ]
        ],
        Ui.AlertDialogFooter[
            Ui.AlertDialogCancel["Cancel"],
            Ui.AlertDialogAction["Continue"]
        ]
    ]
]
```

## Small

Use `.Sm` to make the alert dialog smaller.

<!-- example:alert-dialog-small -->

```csharp
Ui.AlertDialog[
    Ui.AlertDialogTrigger[Ui.Button.Outline["Show Dialog"]],
    Ui.AlertDialogContent.Sm[
        Ui.AlertDialogHeader[
            Ui.AlertDialogTitle["Allow accessory to connect?"],
            Ui.AlertDialogDescription["Do you want to allow the USB accessory to connect to this device?"]
        ],
        Ui.AlertDialogFooter[
            Ui.AlertDialogCancel["Don't allow"],
            Ui.AlertDialogAction["Allow"]
        ]
    ]
]
```

## Media

Use the `AlertDialogMedia` component to add a media element such as an icon or image to the alert dialog.

<!-- example:alert-dialog-media -->

```csharp
Ui.AlertDialog[
    Ui.AlertDialogTrigger[Ui.Button.Outline["Share Project"]],
    Ui.AlertDialogContent[
        Ui.AlertDialogHeader[
            Ui.AlertDialogMedia[Lucide.CircleFadingPlus],
            Ui.AlertDialogTitle["Share this project?"],
            Ui.AlertDialogDescription["Anyone with the link will be able to view and edit this project."]
        ],
        Ui.AlertDialogFooter[
            Ui.AlertDialogCancel["Cancel"],
            Ui.AlertDialogAction["Share"]
        ]
    ]
]
```

## Small with Media

Use `.Sm` to make the alert dialog smaller and the `AlertDialogMedia` component to add a media element such as an icon or image to the alert dialog.

<!-- example:alert-dialog-small-media -->

```csharp
Ui.AlertDialog[
    Ui.AlertDialogTrigger[Ui.Button.Outline["Show Dialog"]],
    Ui.AlertDialogContent.Sm[
        Ui.AlertDialogHeader[
            Ui.AlertDialogMedia[Lucide.Bluetooth],
            Ui.AlertDialogTitle["Allow accessory to connect?"],
            Ui.AlertDialogDescription["Do you want to allow the USB accessory to connect to this device?"]
        ],
        Ui.AlertDialogFooter[
            Ui.AlertDialogCancel["Don't allow"],
            Ui.AlertDialogAction["Allow"]
        ]
    ]
]
```

## Destructive

Use the `AlertDialogAction` component to add a destructive action button to the alert dialog.

<!-- example:alert-dialog-destructive -->

```csharp
Ui.AlertDialog[
    Ui.AlertDialogTrigger[Ui.Button.Destructive["Delete Chat"]],
    Ui.AlertDialogContent.Sm[
        Ui.AlertDialogHeader[
            Ui.AlertDialogMedia.Class("bg-destructive/10 text-destructive dark:bg-destructive/20 dark:text-destructive")[
                Lucide.Trash2
            ],
            Ui.AlertDialogTitle["Delete chat?"],
            Ui.AlertDialogDescription[
                "This will permanently delete this chat conversation. View ",
                A.Href("#")["Settings"],
                " delete any memories saved during this chat."
            ]
        ],
        Ui.AlertDialogFooter[
            Ui.AlertDialogCancel["Cancel"],
            Ui.AlertDialogAction.Destructive["Delete"]
        ]
    ]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### AlertDialog

shadcn's `AlertDialog`: a question that has to be answered. A press outside doesn't close it.

| Step | Takes | |
|---|---|---|
| `.Open` | `bool` | Whether it is open, where the page decides it. |
| `.OnClose` | `Callback` | Runs when it has closed: Escape, the cross, a press outside, a `Close` part. |
| `.OnOpenChange` | `Callback<bool>` | Runs as the reader opens and shuts it. With a trigger inside and `Open`, this is how the page knows it is open. |

### AlertDialogTrigger

shadcn's `AlertDialogTrigger`: what opens it: the button written inside, or a plain one around its words.

### AlertDialogOverlay

shadcn's `AlertDialogOverlay`.

### AlertDialogContent

shadcn's `AlertDialogContent`: the window of an overlay, with the dimmed page behind it. Written only to say something of it: its side, its size.

| Step | Takes | |
|---|---|---|
| `.Size` | `.Sm` | How large it is. `default` when unset. |

### AlertDialogHeader

shadcn's `AlertDialogHeader`: a `<div>`.

### AlertDialogFooter

shadcn's `AlertDialogFooter`: a `<div>`.

### AlertDialogMedia

shadcn's `AlertDialogMedia`: a `<div>`.

### AlertDialogTitle

shadcn's `AlertDialogTitle`: a `<h2>`.

### AlertDialogDescription

shadcn's `AlertDialogDescription`: a `<p>`.

### AlertDialogAction

shadcn's `AlertDialogAction`: yes. It runs its handler and closes the question.

| Step | Takes | |
|---|---|---|
| `.Type` | `.Submit` `.Reset` | What pressing it does to the form it is in. |
| `.Disabled` | `bool` | Whether it is disabled, so the browser refuses the press. |
| `.Variant` | `.Default` `.Outline` `.Secondary` `.Ghost` `.Destructive` `.Link` | shadcn's `variant`; `default` when unset. |
| `.Size` | `.Xs` `.Sm` `.Lg` `.Icon` `.IconXs` `.IconSm` `.IconLg` | shadcn's `size`; `default` when unset. |

### AlertDialogCancel

shadcn's `AlertDialogCancel`: no. Outlined, and it closes the question.

| Step | Takes | |
|---|---|---|
| `.Type` | `.Submit` `.Reset` | What pressing it does to the form it is in. |
| `.Disabled` | `bool` | Whether it is disabled, so the browser refuses the press. |
| `.Variant` | `.Default` `.Outline` `.Secondary` `.Ghost` `.Destructive` `.Link` | shadcn's `variant`; `default` when unset. |
| `.Size` | `.Xs` `.Sm` `.Lg` `.Icon` `.IconXs` `.IconSm` `.IconLg` | shadcn's `size`; `default` when unset. |
