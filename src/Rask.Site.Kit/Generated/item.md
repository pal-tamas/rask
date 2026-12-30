# Item

A versatile component for displaying content with media, title, description, and actions.

<!-- example:item-demo -->

```csharp
Div.Class("flex w-full max-w-md flex-col gap-6")[
    Ui.Item.Outline[
        Ui.ItemContent[
            Ui.ItemTitle["Basic Item"],
            Ui.ItemDescription["A simple item with title and description."]
        ],
        Ui.ItemActions[
            Ui.Button.Outline.Sm["Action"]
        ]
    ],
    Ui.Item.Outline.Sm.Href("#")[
        Ui.ItemMedia[Lucide.BadgeCheck.Class("size-5")],
        Ui.ItemContent[
            Ui.ItemTitle["Your profile has been verified."]
        ],
        Ui.ItemActions[Lucide.ChevronRight.Class("size-4")]
    ]
]
```

The `Item` component is a straightforward flex container that can house nearly any type of content. Use it to display a title, description, and actions. Group it with the `ItemGroup` component to create a list of items.

## Usage

```csharp
Ui.Item[
    Ui.ItemMedia.Icon[Lucide.Package],
    Ui.ItemContent[
        Ui.ItemTitle["Title"],
        Ui.ItemDescription["Description"]
    ],
    Ui.ItemActions[
        Ui.Button["Action"]
    ]
]
```

## Composition

Use the following composition to build an `Item`:

```text
ItemGroup
└── Item
    ├── ItemHeader
    ├── ItemMedia
    ├── ItemContent
    │   ├── ItemTitle
    │   └── ItemDescription
    ├── ItemActions
    └── ItemFooter
```

## Item vs Field

Use `Field` if you need to display a form input such as a checkbox, input, radio, or select.

If you only need to display content such as a title, description, and actions, use `Item`.

## Variant

Use `.Variant` to change the visual style of the item.

<!-- example:item-variant min-h-96 -->

```csharp
Div.Class("flex w-full max-w-md flex-col gap-6")[
    Ui.Item[
        Ui.ItemMedia.Icon[Lucide.Inbox],
        Ui.ItemContent[
            Ui.ItemTitle["Default Variant"],
            Ui.ItemDescription["Transparent background with no border."]
        ]
    ],
    Ui.Item.Outline[
        Ui.ItemMedia.Icon[Lucide.Inbox],
        Ui.ItemContent[
            Ui.ItemTitle["Outline Variant"],
            Ui.ItemDescription["Outlined style with a visible border."]
        ]
    ],
    Ui.Item.Muted[
        Ui.ItemMedia.Icon[Lucide.Inbox],
        Ui.ItemContent[
            Ui.ItemTitle["Muted Variant"],
            Ui.ItemDescription["Muted background for secondary content."]
        ]
    ]
]
```

## Size

Use `.Size` to change the size of the item. Available sizes are `default`, `sm`, and `xs`.

<!-- example:item-size min-h-96 -->

```csharp
Div.Class("flex w-full max-w-md flex-col gap-6")[
    Ui.Item.Outline[
        Ui.ItemMedia.Icon[Lucide.Inbox],
        Ui.ItemContent[
            Ui.ItemTitle["Default Size"],
            Ui.ItemDescription["The standard size for most use cases."]
        ]
    ],
    Ui.Item.Outline.Sm[
        Ui.ItemMedia.Icon[Lucide.Inbox],
        Ui.ItemContent[
            Ui.ItemTitle["Small Size"],
            Ui.ItemDescription["A compact size for dense layouts."]
        ]
    ],
    Ui.Item.Outline.Xs[
        Ui.ItemMedia.Icon[Lucide.Inbox],
        Ui.ItemContent[
            Ui.ItemTitle["Extra Small Size"],
            Ui.ItemDescription["The most compact size available."]
        ]
    ]
]
```

## Icon

Use `ItemMedia` with `.Icon` to display an icon.

<!-- example:item-icon -->

```csharp
Div.Class("flex w-full max-w-lg flex-col gap-6")[
    Ui.Item.Outline[
        Ui.ItemMedia.Icon[Lucide.ShieldAlert],
        Ui.ItemContent[
            Ui.ItemTitle["Security Alert"],
            Ui.ItemDescription["New login detected from unknown device."]
        ],
        Ui.ItemActions[
            Ui.Button.Sm.Outline["Review"]
        ]
    ]
]
```

## Avatar

You can use `ItemMedia` with `.Avatar` to display an avatar.

<!-- example:item-avatar -->

```csharp
Div.Class("flex w-full max-w-lg flex-col gap-6")[
    Ui.Item.Outline[
        Ui.ItemMedia[
            Ui.Avatar.Class("size-10")[
                Ui.AvatarImage.Src("/img/person.svg"),
                Ui.AvatarFallback["ER"]
            ]
        ],
        Ui.ItemContent[
            Ui.ItemTitle["Evil Rabbit"],
            Ui.ItemDescription["Last seen 5 months ago"]
        ],
        Ui.ItemActions[
            Ui.Button.IconSm.Outline.Class("rounded-full").Aria("label", "Invite")[Lucide.Plus]
        ]
    ],
    Ui.Item.Outline[
        Ui.ItemMedia[
            Div.Class("flex -space-x-2 *:data-[slot=avatar]:ring-2 *:data-[slot=avatar]:ring-background *:data-[slot=avatar]:grayscale")[
                Ui.Avatar.Class("hidden sm:flex")[
                    Ui.AvatarImage.Src("/img/person.svg").Alt("@shadcn"),
                    Ui.AvatarFallback["CN"]
                ],
                Ui.Avatar.Class("hidden sm:flex")[
                    Ui.AvatarImage.Src("/img/person.svg").Alt("@maxleiter"),
                    Ui.AvatarFallback["LR"]
                ],
                Ui.Avatar[
                    Ui.AvatarImage.Src("/img/person.svg").Alt("@evilrabbit"),
                    Ui.AvatarFallback["ER"]
                ]
            ]
        ],
        Ui.ItemContent[
            Ui.ItemTitle["No Team Members"],
            Ui.ItemDescription["Invite your team to collaborate on this project."]
        ],
        Ui.ItemActions[
            Ui.Button.Sm.Outline["Invite"]
        ]
    ]
]
```

## Image

Use `ItemMedia` with `.Image` to display an image.

<!-- example:item-image -->

```csharp
var music = new[]
{
    new { Title = "Midnight City Lights", Artist = "Neon Dreams", Album = "Electric Nights", Duration = "3:45" },
    new { Title = "Coffee Shop Conversations", Artist = "The Morning Brew", Album = "Urban Stories", Duration = "4:05" },
    new { Title = "Digital Rain", Artist = "Cyber Symphony", Album = "Binary Beats", Duration = "3:30" },
};

return Div.Class("flex w-full max-w-md flex-col gap-6")[
    Ui.ItemGroup.Class("gap-4")[
        music.Select(song => Ui.Item.Key(song.Title).Outline.Role("listitem").Href("#")[
            Ui.ItemMedia.Image[
                Img.Src($"https://avatar.vercel.sh/{song.Title}").Alt(song.Title).Width(32).Height(32).Class("object-cover grayscale")
            ],
            Ui.ItemContent[
                Ui.ItemTitle.Class("line-clamp-1")[
                    song.Title,
                    " - ",
                    Span.Class("text-muted-foreground")[song.Album]
                ],
                Ui.ItemDescription[song.Artist]
            ],
            Ui.ItemContent.Class("flex-none text-center")[
                Ui.ItemDescription[song.Duration]
            ]
        ])
    ]
];
```

## Group

Use `ItemGroup` to group related items together.

<!-- example:item-group min-h-96 -->

```csharp
var people = new[]
{
    new { Username = "shadcn", Avatar = "/img/person.svg", Email = "shadcn@vercel.com" },
    new { Username = "maxleiter", Avatar = "/img/person.svg", Email = "maxleiter@vercel.com" },
    new { Username = "evilrabbit", Avatar = "/img/person.svg", Email = "evilrabbit@vercel.com" },
};

return Ui.ItemGroup.Class("max-w-sm")[
    people.Select((person, i) => Ui.Item.Key(person.Username).Outline[
        Ui.ItemMedia[
            Ui.Avatar[
                Ui.AvatarImage.Src(person.Avatar).Class("grayscale"),
                Ui.AvatarFallback[
                    person.Username[..1]
                ]
            ]
        ],
        Ui.ItemContent.Class("gap-1")[
            Ui.ItemTitle[person.Username],
            Ui.ItemDescription[person.Email]
        ],
        Ui.ItemActions[
            Ui.Button.Ghost.Icon.Class("rounded-full")[Lucide.Plus]
        ]
    ])
];
```

## Header

Use `ItemHeader` to add a header above the item content.

<!-- example:item-header min-h-96 -->

```csharp
var models = new[]
{
    new { Name = "v0-1.5-sm", Description = "Everyday tasks and UI generation.", Image = "/img/picture.svg", Credit = "Valeria Reverdo on Unsplash" },
    new { Name = "v0-1.5-lg", Description = "Advanced thinking or reasoning.", Image = "/img/picture.svg", Credit = "Michael Oeser on Unsplash" },
    new { Name = "v0-2.0-mini", Description = "Open Source model for everyone.", Image = "/img/picture.svg", Credit = "Cherry Laithang on Unsplash" },
};

return Div.Class("flex w-full max-w-xl flex-col gap-6")[
    Ui.ItemGroup.Class("grid grid-cols-3 gap-4")[
        models.Select(model => Ui.Item.Key(model.Name).Outline[
            Ui.ItemHeader[
                Img.Src(model.Image).Alt(model.Name).Width(128).Height(128).Class("aspect-square w-full rounded-sm object-cover")
            ],
            Ui.ItemContent[
                Ui.ItemTitle[model.Name],
                Ui.ItemDescription[model.Description]
            ]
        ])
    ]
];
```

## Link

The hover and focus states will be applied to the anchor element.

<!-- example:item-link -->

```csharp
Div.Class("flex w-full max-w-md flex-col gap-4")[
    Ui.Item.Href("#")[
        Ui.ItemContent[
            Ui.ItemTitle["Visit our documentation"],
            Ui.ItemDescription["Learn how to get started with our components."]
        ],
        Ui.ItemActions[Lucide.ChevronRight.Class("size-4")]
    ],
    Ui.Item.Outline.Href("#").Target("_blank")[
        Ui.ItemContent[
            Ui.ItemTitle["External resource"],
            Ui.ItemDescription["Opens in a new tab with security attributes."]
        ],
        Ui.ItemActions[Lucide.ExternalLink.Class("size-4")]
    ]
]
```

```csharp
Ui.Item.Href("/dashboard")[
    Ui.ItemMedia.Icon[Lucide.Home],
    Ui.ItemContent[
        Ui.ItemTitle["Dashboard"],
        Ui.ItemDescription["Overview of your account and activity."]
    ]
]
```

With an address the whole item is a link.

## Dropdown

<!-- example:item-dropdown -->

```csharp
var people = new[]
{
    new { Username = "shadcn", Avatar = "/img/person.svg", Email = "shadcn@vercel.com" },
    new { Username = "maxleiter", Avatar = "/img/person.svg", Email = "maxleiter@vercel.com" },
    new { Username = "evilrabbit", Avatar = "/img/person.svg", Email = "evilrabbit@vercel.com" },
};

return Ui.DropdownMenu[
    Ui.DropdownMenuTrigger[Ui.Button.Outline["Select ", Lucide.ChevronDown]],
    Ui.DropdownMenuContent.Class("w-48").Align(Ui.Align.End)[
        Ui.DropdownMenuGroup[
            people.Select(person => Ui.DropdownMenuItem.Key(person.Username)[
                Ui.Item.Xs.Class("w-full p-2")[
                    Ui.ItemMedia[
                        Ui.Avatar.Class("size-[--spacing(6.5)]")[
                            Ui.AvatarImage.Src(person.Avatar).Class("grayscale"),
                            Ui.AvatarFallback[
                                person.Username[..1]
                            ]
                        ]
                    ],
                    Ui.ItemContent.Class("gap-0")[
                        Ui.ItemTitle[person.Username],
                        Ui.ItemDescription.Class("leading-none")[person.Email]
                    ]
                ]
            ])
        ]
    ]
];
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### ItemGroup

shadcn's `ItemGroup`: a `<div>`.

A container that groups related items together with consistent styling.

```csharp
Ui.ItemGroup[Ui.Item, Ui.Item]
```

### ItemSeparator

shadcn's `ItemSeparator`: a `<div>`.

A separator between items in a group.

```csharp
Ui.ItemGroup[Ui.Item, Ui.ItemSeparator, Ui.Item]
```

### Item

A row of a list: a picture or an icon, a title with its description, and what can be done with it.

The main component for displaying content with media, title, description, and actions.

| Step | Takes | |
|---|---|---|
| `.Variant` | `.Outline` `.Muted` | shadcn's `variant`; `default` when unset. |
| `.Size` | `.Sm` `.Xs` | shadcn's `size`; `default` when unset. |
| `.Href` | `RouteUrl` | Where it goes: a page of the app, or any address. It is then an `<a>`. |
| `.Target` | `string` | Where it opens: `_blank` for a new tab, which then learns nothing of the page it came from. |

### ItemMedia

shadcn's `ItemMedia`: a `<div>`.

Use `ItemMedia` to display media content such as icons, images, or avatars.

```csharp
Ui.ItemMedia.Icon[Lucide.Package]
```

```csharp
Ui.ItemMedia.Image[Img.Src("...").Alt("...")]
```

| Step | Takes | |
|---|---|---|
| `.Variant` | `.Icon` `.Image` | shadcn's `variant`; `default` when unset. |

### ItemContent

shadcn's `ItemContent`: a `<div>`.

Wraps the title and description of the item.

```csharp
Ui.ItemContent[
    Ui.ItemTitle["Title"],
    Ui.ItemDescription["Description"]
]
```

### ItemTitle

shadcn's `ItemTitle`: a `<div>`.

Displays the title of the item.

```csharp
Ui.ItemTitle["Item Title"]
```

### ItemDescription

shadcn's `ItemDescription`: a `<p>`.

Displays the description of the item.

```csharp
Ui.ItemDescription["Item description"]
```

### ItemActions

shadcn's `ItemActions`: a `<div>`.

Container for action buttons or other interactive elements.

```csharp
Ui.ItemActions[
    Ui.Button["Action"]
]
```

### ItemHeader

shadcn's `ItemHeader`: a `<div>`.

Displays a header above the item content.

```csharp
Ui.Item[
    Ui.ItemHeader["Header"],
    Ui.ItemContent["..."]
]
```

### ItemFooter

shadcn's `ItemFooter`: a `<div>`.

Displays a footer below the item content.

```csharp
Ui.Item[
    Ui.ItemContent["..."],
    Ui.ItemFooter["Footer"]
]
```
