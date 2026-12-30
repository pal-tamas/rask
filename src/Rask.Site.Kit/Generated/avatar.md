# Avatar

An image element with a fallback for representing the user.

<!-- example:avatar-demo min-h-72 -->

```csharp
Div.Class("flex flex-row flex-wrap items-center gap-6 md:gap-12")[
    Ui.Avatar[
        Ui.AvatarImage.Src("/img/person.svg").Alt("@shadcn").Class("grayscale"),
        Ui.AvatarFallback["CN"]
    ],
    Ui.Avatar[
        Ui.AvatarImage.Src("/img/person.svg").Alt("@evilrabbit"),
        Ui.AvatarFallback["ER"],
        Ui.AvatarBadge.Class("bg-green-600 dark:bg-green-800")
    ],
    Ui.AvatarGroup.Class("grayscale")[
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
        ],
        Ui.AvatarGroupCount["+3"]
    ]
]
```

## Usage

```csharp
Ui.Avatar[
    Ui.AvatarImage.Src("/img/person.svg"),
    Ui.AvatarFallback["CN"]
]
```

## Composition

Use the following composition to build an `Avatar`:

```text
Avatar
├── AvatarImage
├── AvatarFallback
└── AvatarBadge
```

Use the following composition to build an `AvatarGroup`:

```text
AvatarGroup
├── Avatar
│   ├── AvatarImage
│   ├── AvatarFallback
│   └── AvatarBadge
├── Avatar
│   ├── AvatarImage
│   ├── AvatarFallback
│   └── AvatarBadge
└── AvatarGroupCount
```

## Basic

A basic avatar component with an image and a fallback.

<!-- example:avatar-basic -->

```csharp
Ui.Avatar[
    Ui.AvatarImage.Src("/img/person.svg").Alt("@shadcn").Class("grayscale"),
    Ui.AvatarFallback["CN"]
]
```

## Badge

Use the `AvatarBadge` component to add a badge to the avatar. The badge is positioned at the bottom right of the avatar.

<!-- example:avatar-badge -->

```csharp
Ui.Avatar[
    Ui.AvatarImage.Src("/img/person.svg").Alt("@shadcn"),
    Ui.AvatarFallback["CN"],
    Ui.AvatarBadge.Class("bg-green-600 dark:bg-green-800")
]
```

Use `.Class` to add custom styles to the badge such as custom colors, sizes, etc.

```csharp
Ui.Avatar[
    Ui.AvatarImage.Src("/img/person.svg").Alt("@shadcn"),
    Ui.AvatarFallback["CN"],
    Ui.AvatarBadge.Class("bg-green-600 dark:bg-green-800")
]
```

## Badge with Icon

You can also use an icon inside `AvatarBadge`.

<!-- example:avatar-badge-icon -->

```csharp
Ui.Avatar.Class("grayscale")[
    Ui.AvatarImage.Src("/img/person.svg").Alt("@pranathip"),
    Ui.AvatarFallback["PP"],
    Ui.AvatarBadge[Lucide.Plus]
]
```

## Avatar Group

Use the `AvatarGroup` component to add a group of avatars.

<!-- example:avatar-group -->

```csharp
Ui.AvatarGroup.Class("grayscale")[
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
```

## Avatar Group Count

Use `AvatarGroupCount` to add a count to the group.

<!-- example:avatar-group-count -->

```csharp
Ui.AvatarGroup.Class("grayscale")[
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
    ],
    Ui.AvatarGroupCount["+3"]
]
```

## Avatar Group with Icon

You can also use an icon inside `AvatarGroupCount`.

<!-- example:avatar-group-count-icon -->

```csharp
Ui.AvatarGroup.Class("grayscale")[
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
    ],
    Ui.AvatarGroupCount[Lucide.Plus]
]
```

## Sizes

Use `.Size` to change the size of the avatar.

<!-- example:avatar-size -->

```csharp
Div.Class("flex flex-wrap items-center gap-2 grayscale")[
    Ui.Avatar.Sm[
        Ui.AvatarImage.Src("/img/person.svg").Alt("@shadcn"),
        Ui.AvatarFallback["CN"]
    ],
    Ui.Avatar[
        Ui.AvatarImage.Src("/img/person.svg").Alt("@shadcn"),
        Ui.AvatarFallback["CN"]
    ],
    Ui.Avatar.Lg[
        Ui.AvatarImage.Src("/img/person.svg").Alt("@shadcn"),
        Ui.AvatarFallback["CN"]
    ]
]
```

## Dropdown

You can use the `Avatar` component as a trigger for a dropdown menu.

<!-- example:avatar-dropdown -->

```csharp
Ui.DropdownMenu[
    Ui.DropdownMenuTrigger[
        Ui.Button.Ghost.Icon.Class("rounded-full")[
            Ui.Avatar[
                Ui.AvatarImage.Src("/img/person.svg").Alt("shadcn"),
                Ui.AvatarFallback["CN"]
            ]
        ]
    ],
    Ui.DropdownMenuContent.Class("w-32")[
        Ui.DropdownMenuGroup[
            Ui.DropdownMenuItem["Profile"],
            Ui.DropdownMenuItem["Billing"],
            Ui.DropdownMenuItem["Settings"]
        ],
        Ui.DropdownMenuSeparator,
        Ui.DropdownMenuGroup[
            Ui.DropdownMenuItem.Destructive["Log out"]
        ]
    ]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Avatar

shadcn's `Avatar`: a `<span>`.

The `Avatar` component is the root component that wraps the avatar image and fallback.

| Step | Takes | |
|---|---|---|
| `.Size` | `.Sm` `.Lg` | shadcn's `size`; `default` when unset. |

### AvatarImage

shadcn's `AvatarImage`: the picture, over the fallback. One that can't be loaded gives way to it.

The `AvatarImage` component displays the avatar image.

| Step | Takes | |
|---|---|---|
| `.Src` | `string` | The picture's address. |
| `.Alt` | `string` | Who or what it shows. |

### AvatarFallback

shadcn's `AvatarFallback`: a `<span>`.

The `AvatarFallback` component displays a fallback when the image fails to load.

### AvatarBadge

shadcn's `AvatarBadge`: a `<span>`.

The `AvatarBadge` component displays a badge indicator on the avatar, typically positioned at the bottom right.

### AvatarGroup

shadcn's `AvatarGroup`: a `<div>`.

The `AvatarGroup` component displays a group of avatars with overlapping styling.

### AvatarGroupCount

shadcn's `AvatarGroupCount`: a `<div>`.

The `AvatarGroupCount` component displays a count indicator in an avatar group, typically showing the number of additional avatars.
