# Drawer

A drawer component.

<!-- example:drawer-demo -->

```csharp
private static DeliveryTimeRow[] DeliveryTimes =>
[
    new("asap", "delivery-asap", "Standard delivery", "25–35 min · Driver assigned now", Badge: "Fastest"),
    new("5-00", "delivery-5-00", "5:00 PM – 5:15 PM", "Prep starts at 4:45 PM"),
    new("5-30", "delivery-5-30", "5:30 PM – 5:45 PM", "Good if you're heading home"),
    new("6-00", "delivery-6-00", "6:00 PM – 6:15 PM", "Most popular · High demand"),
    new("6-30", "delivery-6-30", "6:30 PM – 6:45 PM", "Last slot before kitchen closes"),
];
private bool Open { get; set; }
private string DeliveryTime { get; set; } = "asap";

protected override Component? Render() =>
    Ui.Drawer.Open(Open).OnOpenChange(open => { Open = open; }).SwipeDirection(Ui.SwipeDirection.Right)[
        Ui.DrawerTrigger[Ui.Button.Secondary["Open Drawer"]],
        Ui.DrawerContent[
            Ui.DrawerHeader[
                Ui.DrawerTitle["Pick a delivery time"],
                Ui.DrawerDescription["We'll prepare your order as soon as possible."]
            ],
            Div.Class("flex-1 scroll-fade overflow-y-auto p-4")[
                Ui.RadioGroup.Bind(() => DeliveryTime).Class("gap-2")[
                    DeliveryTimes.Select(time => Ui.FieldLabel.Key(time.Value).For(time.Id)[
                        Ui.Field.Horizontal[
                            Ui.FieldContent[
                                Ui.FieldTitle.Class("flex items-center gap-2")[
                                    time.Label,
                                    time.Badge is not null ? (Component)Ui.Badge.Secondary[time.Badge] : null
                                ],
                                Ui.FieldDescription[time.Description]
                            ],
                            Ui.RadioGroupItem.Value(time.Value).Id(time.Id)
                        ]
                    ])
                ]
            ],
            Ui.DrawerFooter[
                Ui.Button.OnClick(HandleConfirm).Class("h-[34px]")["Confirm Delivery Time"],
                Ui.DrawerClose[Ui.Button.Outline["Cancel"]]
            ]
        ]
    ];

private void HandleConfirm()
{
    var selected = DeliveryTimes.First(time => time.Value == DeliveryTime);
    Open = false;
    Toast.Show(selected.Label).Heading("Delivery time confirmed");
}

private sealed record DeliveryTimeRow(string Value, string Id, string Label, string Description, string? Badge = null);
```

If you installed the previous version, see the [migration guide](#migrating-from-vaul).

## Usage

```csharp
Ui.Drawer[
    Ui.DrawerTrigger[Ui.Button.Outline["Open"]],
    Ui.DrawerContent[
        Ui.DrawerHeader[
            Ui.DrawerTitle["Are you absolutely sure?"],
            Ui.DrawerDescription["This action cannot be undone."]
        ],
        Div.Class("p-4"),
        Ui.DrawerFooter[
            Ui.Button["Submit"],
            Ui.DrawerClose[Ui.Button.Outline["Cancel"]]
        ]
    ]
]
```

A drawer inside another one stands in front of it, and the one behind is seen to step back.

## Composition

Use the following composition to build a `Drawer`:

```text
Drawer
├── DrawerTrigger
└── DrawerContent
    ├── DrawerHeader
    │   ├── DrawerTitle
    │   └── DrawerDescription
    └── DrawerFooter
```

## Custom Sizes

A vertical drawer sizes itself to its content and is capped at `calc(100dvh - 6rem)` by default. A side drawer spans `75%` of the viewport width, or `24rem` on larger screens.

To customize the height of a vertical drawer, use the `h-*` and `max-h-*` utilities on `DrawerContent`.

To customize the width of a side drawer, use the `w-*` and `max-w-*` utilities on `DrawerContent`.

When the same component renders in multiple directions, scope an override to one axis using the `data-[swipe-axis=*]` variants.

To make a region of the drawer scrollable, make the scroll container a flex item. Avoid `h-full`, which does not resolve inside a content-sized drawer.

```csharp
Ui.DrawerContent[
    Ui.DrawerHeader["..."],
    Div.Class("flex-1 overflow-y-auto p-4"),
    Ui.DrawerFooter["..."]
]
```

## Styling

The drawer exposes CSS variables for style-level customization. Set the sizing variables on `DrawerContent`. Set the overlay variable on `[data-slot=drawer-overlay]` in your CSS.

| Variable                       | Default                | Description                                                             |
| ------------------------------ | ---------------------- | ----------------------------------------------------------------------- |
| `--drawer-inset`               | `0px`                  | Floats the drawer from the viewport edges.                              |
| `--drawer-bleed-background`    | `var(--color-popover)` | Fills the gap behind the drawer on swipe overshoot.                     |
| `--drawer-overlay-min-opacity` | `0`                    | Minimum overlay opacity. Defaults to `0.5` when snap points are active. |

The drawer also sets data attributes you can target with variants such as `data-[swipe-direction=down]:` on `DrawerContent`, or `group-data-[swipe-axis=y]/drawer-popup:` on its descendants.

| Attribute                 | Values                        | Set when                              |
| ------------------------- | ----------------------------- | ------------------------------------- |
| `data-swipe-direction`    | `up`, `right`, `down`, `left` | Always.                               |
| `data-swipe-axis`         | `x`, `y`                      | Always.                               |
| `data-snap-points`        | Present                       | The drawer has snap points.           |
| `data-expanded`           | Present                       | The drawer is at the full snap point. |
| `data-swiping`            | Present                       | A swipe is in progress.               |
| `data-nested-drawer-open` | Present                       | A nested drawer is open on top.       |

## Position

Use `.SwipeDirection` to set the side of the drawer.

Available options are `up`, `right`, `down`, and `left`.

<!-- example:drawer-sides -->

```csharp
Ui.Drawer.SwipeDirection(Ui.SwipeDirection.Left)[
    Ui.DrawerTrigger[Ui.Button.Secondary["Open Left Drawer"]],
    Ui.DrawerContent[
        Ui.DrawerHeader[
            Ui.DrawerTitle["Move Goal"],
            Ui.DrawerDescription["Set your daily activity goal."]
        ],
        Div.Class("flex-1 p-4")[Div.Class("size-full rounded-2xl bg-muted")],
        Ui.DrawerFooter[
            Ui.DrawerClose[Ui.Button["Close"]]
        ]
    ]
]
```

## Swipe Handle

Use `showSwipeHandle` on `Drawer` to render a swipe handle.

<!-- example:drawer-swipe-handle -->

```csharp
Ui.Drawer.ShowSwipeHandle()[
    Ui.DrawerTrigger[Ui.Button.Secondary["Open Drawer"]],
    Ui.DrawerContent[
        Ui.DrawerHeader[
            Ui.DrawerTitle["Drawer"],
            Ui.DrawerDescription["Drawer with a swipe handle."]
        ],
        Div.Class("flex-1 p-4")[
            Div.Class("rounded-2xl bg-muted group-data-[swipe-axis=x]/drawer-popup:size-full group-data-[swipe-axis=y]/drawer-popup:h-80 group-data-[swipe-axis=y]/drawer-popup:w-full")
        ],
        Ui.DrawerFooter[
            Ui.DrawerClose[Ui.Button["Close"]]
        ]
    ]
]
```

## Nested

Open drawers from inside another drawer. Parent drawers stay mounted and stack behind the frontmost drawer.

<!-- example:drawer-nested -->

```csharp
Ui.Drawer.SwipeDirection(Ui.SwipeDirection.Right)[
    Ui.DrawerTrigger[Ui.Button.Secondary["Open Drawer"]],
    Ui.DrawerContent[
        Ui.DrawerHeader[
            Ui.DrawerTitle["Drawer"],
            Ui.DrawerDescription["Open another drawer from the same direction."]
        ],
        Div.Class("flex-1 p-4")[
            Div.Class("bg-muted group-data-[swipe-axis=x]/drawer-popup:size-full group-data-[swipe-axis=y]/drawer-popup:aspect-video group-data-[swipe-axis=y]/drawer-popup:w-full")
        ],
        Ui.DrawerFooter[
            Ui.Drawer.SwipeDirection(Ui.SwipeDirection.Right)[
                Ui.DrawerTrigger[Ui.Button.Outline["Open Nested Drawer"]],
                Ui.DrawerContent[
                    Ui.DrawerHeader[
                        Ui.DrawerTitle["Nested Drawer"],
                        Ui.DrawerDescription["The parent drawer stays mounted behind this one."]
                    ],
                    Div.Class("flex-1 p-4")[
                        Div.Class("bg-muted group-data-[swipe-axis=x]/drawer-popup:size-full group-data-[swipe-axis=y]/drawer-popup:aspect-video group-data-[swipe-axis=y]/drawer-popup:w-full")
                    ],
                    Ui.DrawerFooter[
                        Ui.Drawer.SwipeDirection(Ui.SwipeDirection.Right)[
                            Ui.DrawerTrigger[Ui.Button.Outline["Open Third Drawer"]],
                            Ui.DrawerContent[
                                Ui.DrawerHeader[
                                    Ui.DrawerTitle["Third Drawer"],
                                    Ui.DrawerDescription["Two drawers are stacked behind this one."]
                                ],
                                Div.Class("flex-1 p-4")[
                                    Div.Class("bg-muted group-data-[swipe-axis=x]/drawer-popup:size-full group-data-[swipe-axis=y]/drawer-popup:aspect-video group-data-[swipe-axis=y]/drawer-popup:w-full")
                                ],
                                Ui.DrawerFooter[
                                    Ui.Drawer.SwipeDirection(Ui.SwipeDirection.Right)[
                                        Ui.DrawerTrigger[Ui.Button.Outline["Open Fourth Drawer"]],
                                        Ui.DrawerContent[
                                            Ui.DrawerHeader[
                                                Ui.DrawerTitle["Fourth Drawer"],
                                                Ui.DrawerDescription["This is the frontmost drawer in the stack."]
                                            ],
                                            Div.Class("flex-1 p-4")[
                                                Div.Class("bg-muted group-data-[swipe-axis=x]/drawer-popup:size-full group-data-[swipe-axis=y]/drawer-popup:aspect-video group-data-[swipe-axis=y]/drawer-popup:w-full")
                                            ],
                                            Ui.DrawerFooter[
                                                Ui.DrawerClose[Ui.Button.Outline["Close"]]
                                            ]
                                        ]
                                    ],
                                    Ui.DrawerClose[Ui.Button.Outline["Close"]]
                                ]
                            ]
                        ],
                        Ui.DrawerClose[Ui.Button.Outline["Close"]]
                    ]
                ]
            ],
            Ui.DrawerClose[Ui.Button.Outline["Close"]]
        ]
    ]
]
```

## Non Modal

Set `.Modal(false)` to allow interaction with the rest of the page while the drawer is open. Combine with `disablePointerDismissal` to prevent the drawer from closing on outside presses. Use `modal="trap-focus"` to keep focus inside the drawer while leaving scroll and pointer interaction unrestricted.

<!-- example:drawer-non-modal -->

```csharp
Ui.Drawer.Modal(false).DisablePointerDismissal().SwipeDirection(Ui.SwipeDirection.Right)[
    Ui.DrawerTrigger[Ui.Button.Outline["Non Modal"]],
    Ui.DrawerContent[
        Ui.DrawerHeader[
            Ui.DrawerTitle["Non Modal Drawer"]
        ],
        Div.Class("flex-1 p-4")[
            Div.Class("rounded-2xl bg-muted group-data-[swipe-axis=x]/drawer-popup:size-full group-data-[swipe-axis=y]/drawer-popup:h-80 group-data-[swipe-axis=y]/drawer-popup:w-full")
        ],
        Ui.DrawerFooter[
            Ui.DrawerClose[Ui.Button["Close"]]
        ]
    ]
]
```

## Snap Points

Use `snapPoints` to snap a drawer to preset heights. Numbers between `0` and `1` represent fractions of the viewport. Numbers greater than `1` are treated as pixel values. String values support `px` and `rem` units. Snap points apply to vertical drawers.

Track the active snap point with the controlled `snapPoint` and `.OnSnapPointChange`. At the full snap point, the drawer gets a `data-expanded` attribute you can style with the `data-expanded:` variant.

<!-- example:drawer-snap-points -->

```csharp
Ui.Drawer.SnapPoints(["31rem", 1]).ShowSwipeHandle()[
    Ui.DrawerTrigger[Ui.Button.Outline["Open Snap Drawer"]],
    Ui.DrawerContent[
        Ui.DrawerHeader[
            Ui.DrawerTitle["Snap points"],
            Ui.DrawerDescription["Drag the drawer to snap between a compact peek and a near full-height view."]
        ],
        Div.Class("flex-1 p-4")[
            Div.Class("rounded-2xl bg-muted group-data-[swipe-axis=x]/drawer-popup:size-full group-data-[swipe-axis=y]/drawer-popup:h-80 group-data-[swipe-axis=y]/drawer-popup:w-full")
        ],
        Ui.DrawerFooter[
            Ui.DrawerClose[Ui.Button["Close"]]
        ]
    ]
]
```

## Responsive

You can combine the `Dialog` and `Drawer` components to create a responsive dialog. This renders a `Dialog` component on desktop and a `Drawer` on mobile.

<!-- example:drawer-dialog -->

```csharp
private readonly Answers _answers = new();

protected override Component? Render() =>
    Div[
        Ui.Dialog[
            Ui.DialogTrigger[Ui.Button.Outline.Class("hidden md:inline-flex")["Edit Profile"]],
            Ui.DialogContent.Class("sm:max-w-[425px]")[
                Ui.DialogHeader[
                    Ui.DialogTitle["Edit profile"],
                    Ui.DialogDescription["Make changes to your profile here. Click save when you're done."]
                ],
                ProfileForm("dialog")
            ]
        ],
        Ui.Drawer[
            Ui.DrawerTrigger[Ui.Button.Outline.Class("md:hidden")["Edit Profile"]],
            Ui.DrawerContent[
                Ui.DrawerHeader.Class("text-left")[
                    Ui.DrawerTitle["Edit profile"],
                    Ui.DrawerDescription["Make changes to your profile here. Click save when you're done."]
                ],
                Div.Class("p-4")[ProfileForm("drawer")]
            ]
        ]
    ];

private Component ProfileForm(string within) =>
    Form.Model(_answers).OnSubmit(_ => { }).Class("grid items-start gap-6")[
        Div.Class("grid gap-3")[
            Ui.Label.For($"{within}-email")["Email"],
            Ui.Input.Bind(() => _answers.Email).Type(InputType.Email).Id($"{within}-email")
        ],
        Div.Class("grid gap-3")[
            Ui.Label.For($"{within}-username")["Username"],
            Ui.Input.Bind(() => _answers.Username).Id($"{within}-username")
        ],
        Ui.Button.Submit["Save changes"]
    ];

private sealed class Answers
{
    public string Email { get; set; } = "shadcn@example.com";

    public string Username { get; set; } = "@shadcn";
}
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Drawer

shadcn's `Drawer`: a panel from the edge of the screen, which a swipe puts away.

| Step | Takes | |
|---|---|---|
| `.SwipeDirection` | `.Up` `.Right` `.Down` `.Left` | The swipe that puts it away, and so the side it stands on. `Down`, at the foot of the screen, when unset. |
| `.ShowSwipeHandle` | `bool` | Whether it shows the bar it is taken by. |
| `.SnapPoints` | `IReadOnlyList<Ui.SnapPoint>` | The heights it comes to rest at, for one that is swiped up and down: `.SnapPoints(["31rem", 1])`. It opens at the first. |
| `.SnapPoint` | `Ui.SnapPoint` | The height it rests at, where the page says it; with `OnSnapPointChange`, which says where the reader left it. |
| `.OnSnapPointChange` | `Callback<Ui.SnapPoint>` | Runs when the reader has moved it to another of its heights. |
| `.SnapToSequentialPoints` | `bool` | Whether a swipe goes to the next height and no further, however fast. |
| `.Modal` | `bool` | Whether the page behind it waits until it is closed. `true` when unset; with `false` the page stays in use. |
| `.DisablePointerDismissal` | `bool` | Whether a press outside it leaves it open. |
| `.Open` | `bool` | Whether it is open, where the page decides it. |
| `.OnClose` | `Callback` | Runs when it has closed: Escape, the cross, a press outside, a `Close` part. |
| `.OnOpenChange` | `Callback<bool>` | Runs as the reader opens and shuts it. With a trigger inside and `Open`, this is how the page knows it is open. |

### DrawerTrigger

shadcn's `DrawerTrigger`: what opens it: the button written inside, or a plain one around its words.

### DrawerClose

shadcn's `DrawerClose`: what closes the dialog it stands in: the button written inside, or a plain one around its words.

### DrawerOverlay

shadcn's `DrawerOverlay`.

### DrawerSwipeHandle

shadcn's `DrawerSwipeHandle`: a `<div>`.

### DrawerContent

shadcn's `DrawerContent`: the window of an overlay, with the dimmed page behind it. Written only to say something of it: its side, its size.

### DrawerHeader

shadcn's `DrawerHeader`: a `<div>`.

### DrawerFooter

shadcn's `DrawerFooter`: a `<div>`.

### DrawerTitle

shadcn's `DrawerTitle`: a `<h2>`.

### DrawerDescription

shadcn's `DrawerDescription`: a `<p>`.
