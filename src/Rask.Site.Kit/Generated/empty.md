# Empty

Use the Empty component to display an empty state.

<!-- example:empty-demo min-h-96 p-0 -->

```csharp
Ui.Empty[
    Ui.EmptyHeader[
        Ui.EmptyMedia.Icon[Lucide.FolderCode],
        Ui.EmptyTitle["No Projects Yet"],
        Ui.EmptyDescription["You haven't created any projects yet. Get started by creating your first project."]
    ],
    Ui.EmptyContent.Class("flex-row justify-center gap-2")[
        Ui.Button["Create Project"],
        Ui.Button.Outline["Import Project"]
    ],
    Ui.Button.Link.Sm.Class("text-muted-foreground").Href("#")["Learn More ", Lucide.ArrowUpRight]
]
```

## Usage

```csharp
Ui.Empty[
    Ui.EmptyHeader[
        Ui.EmptyMedia.Icon[Lucide.Package],
        Ui.EmptyTitle["No data"],
        Ui.EmptyDescription["No data found"]
    ],
    Ui.EmptyContent[
        Ui.Button["Add data"]
    ]
]
```

## Composition

Use the following composition to build an `Empty` state:

```text
Empty
├── EmptyHeader
│   ├── EmptyMedia
│   ├── EmptyTitle
│   └── EmptyDescription
└── EmptyContent
```

## Outline

Use the `border` utility class to create an outline empty state.

<!-- example:empty-outline min-h-96 p-6 md:p-10 -->

```csharp
Ui.Empty.Class("border border-dashed")[
    Ui.EmptyHeader[
        Ui.EmptyMedia.Icon[Lucide.Cloud],
        Ui.EmptyTitle["Cloud Storage Empty"],
        Ui.EmptyDescription["Upload files to your cloud storage to access them anywhere."]
    ],
    Ui.EmptyContent[
        Ui.Button.Outline.Sm["Upload Files"]
    ]
]
```

## Background

Use the `bg-*` and `bg-gradient-*` utilities to add a background to the empty state.

<!-- example:empty-background min-h-96 p-0 -->

```csharp
Ui.Empty.Class("h-full bg-muted/30")[
    Ui.EmptyHeader[
        Ui.EmptyMedia.Icon[Lucide.Bell],
        Ui.EmptyTitle["No Notifications"],
        Ui.EmptyDescription.Class("max-w-xs text-pretty")["You're all caught up. New notifications will appear here."]
    ],
    Ui.EmptyContent[
        Ui.Button.Outline[Lucide.RefreshCcw, "Refresh"]
    ]
]
```

## Avatar

Use the `EmptyMedia` component to display an avatar in the empty state.

<!-- example:empty-avatar min-h-96 p-0 -->

```csharp
Ui.Empty[
    Ui.EmptyHeader[
        Ui.EmptyMedia[
            Ui.Avatar.Class("size-12")[
                Ui.AvatarImage.Src("/img/person.svg").Class("grayscale"),
                Ui.AvatarFallback["LR"]
            ]
        ],
        Ui.EmptyTitle["User Offline"],
        Ui.EmptyDescription["This user is currently offline. You can leave a message to notify them or try again later."]
    ],
    Ui.EmptyContent[
        Ui.Button.Sm["Leave Message"]
    ]
]
```

## Avatar Group

Use the `EmptyMedia` component to display an avatar group in the empty state.

<!-- example:empty-avatar-group min-h-96 p-0 -->

```csharp
Ui.Empty[
    Ui.EmptyHeader[
        Ui.EmptyMedia[
            Div.Class("flex -space-x-2 *:data-[slot=avatar]:size-12 *:data-[slot=avatar]:ring-2 *:data-[slot=avatar]:ring-background *:data-[slot=avatar]:grayscale")[
                Ui.Avatar[
                    Ui.AvatarImage.Src("/img/person.svg").Alt("@shadcn"),
                    Ui.AvatarFallback["CN"]
                ],
                Ui.Avatar[
                    Ui.AvatarImage.Src("/img/person.svg").Alt("@maxleiter"),
                    Ui.AvatarFallback["LR"]
                ],
                Ui.Avatar[
                    Ui.AvatarImage.Src("/img/person.svg").Alt("@evilrabbit"),
                    Ui.AvatarFallback["ER"]
                ]
            ]
        ],
        Ui.EmptyTitle["No Team Members"],
        Ui.EmptyDescription["Invite your team to collaborate on this project."]
    ],
    Ui.EmptyContent[
        Ui.Button.Sm[Lucide.Plus, "Invite Members"]
    ]
]
```

## InputGroup

You can add an `InputGroup` component to the `EmptyContent` component.

<!-- example:empty-input-group min-h-96 p-0 -->

```csharp
Ui.Empty[
    Ui.EmptyHeader[
        Ui.EmptyTitle["404 - Not Found"],
        Ui.EmptyDescription["The page you're looking for doesn't exist. Try searching for what you need below."]
    ],
    Ui.EmptyContent[
        Ui.InputGroup.Class("sm:w-3/4")[
            Ui.InputGroupInput.Placeholder("Try searching for pages..."),
            Ui.InputGroupAddon[Lucide.Search],
            Ui.InputGroupAddon.InlineEnd[
                Ui.Kbd["/"]
            ]
        ],
        Ui.EmptyDescription[
            "Need help? ",
            A.Href("#")["Contact support"]
        ]
    ]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Empty

shadcn's `Empty`: a `<div>`.

The main component of the empty state. Wraps the `EmptyHeader` and `EmptyContent` components.

```csharp
Ui.Empty[Ui.EmptyHeader, Ui.EmptyContent]
```

### EmptyHeader

shadcn's `EmptyHeader`: a `<div>`.

The `EmptyHeader` component wraps the empty media, title, and description.

```csharp
Ui.EmptyHeader[Ui.EmptyMedia, Ui.EmptyTitle, Ui.EmptyDescription]
```

### EmptyMedia

shadcn's `EmptyMedia`: a `<div>`.

Use the `EmptyMedia` component to display the media of the empty state such as an icon or an image. You can also use it to display other components such as an avatar.

```csharp
Ui.EmptyMedia.Icon[Lucide.Package]
```

```csharp
Ui.EmptyMedia[
    Ui.Avatar[
        Ui.AvatarImage.Src("..."),
        Ui.AvatarFallback["CN"]
    ]
]
```

| Step | Takes | |
|---|---|---|
| `.Variant` | `.Icon` | shadcn's `variant`; `default` when unset. |

### EmptyTitle

shadcn's `EmptyTitle`: a `<div>`.

Use the `EmptyTitle` component to display the title of the empty state.

```csharp
Ui.EmptyTitle["No data"]
```

### EmptyDescription

shadcn's `EmptyDescription`: a `<div>`.

Use the `EmptyDescription` component to display the description of the empty state.

```csharp
Ui.EmptyDescription["You do not have any notifications."]
```

### EmptyContent

shadcn's `EmptyContent`: a `<div>`.

Use the `EmptyContent` component to display the content of the empty state such as a button, input or a link.

```csharp
Ui.EmptyContent[
    Ui.Button["Add Project"]
]
```
