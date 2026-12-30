# Card

Displays a card with header, content, and footer.

<!-- example:card-demo min-h-[30rem] -->

```csharp
private readonly Answers _answers = new();

protected override Component? Render() =>
    Ui.Card.Class("w-full max-w-sm")[
        Ui.CardHeader[
            Ui.CardTitle["Login to your account"],
            Ui.CardDescription["Enter your email below to login to your account"],
            Ui.CardAction[
                Ui.Button.Link["Sign Up"]
            ]
        ],
        Ui.CardContent[
            Form.Model(_answers).OnSubmit(_ => { })[
                Div.Class("flex flex-col gap-6")[
                    Div.Class("grid gap-2")[
                        Ui.Label.For("email")["Email"],
                        Ui.Input.Bind(() => _answers.Email).Id("email").Type(InputType.Email).Placeholder("m@example.com")
                    ],
                    Div.Class("grid gap-2")[
                        Div.Class("flex items-center")[
                            Ui.Label.For("password")["Password"],
                            A.Href("#").Class("ml-auto inline-block text-sm underline-offset-4 hover:underline")[
                                "Forgot your password?"
                            ]
                        ],
                        Ui.Input.Bind(() => _answers.Password).Id("password").Type(InputType.Password)
                    ]
                ]
            ]
        ],
        Ui.CardFooter.Class("flex-col gap-2")[
            Ui.Button.Submit.Class("w-full")["Login"],
            Ui.Button.Outline.Class("w-full")["Login with Google"]
        ]
    ];

private sealed class Answers
{
    public string Email { get; set; } = "";

    public string Password { get; set; } = "";
}
```

## Usage

```csharp
Ui.Card[
    Ui.CardHeader[
        Ui.CardTitle["Card Title"],
        Ui.CardDescription["Card Description"],
        Ui.CardAction["Card Action"]
    ],
    Ui.CardContent[
        P["Card Content"]
    ],
    Ui.CardFooter[
        P["Card Footer"]
    ]
]
```

## Composition

Use the following composition to build a `Card`:

```text
Card
├── CardHeader
│   ├── CardTitle
│   ├── CardDescription
│   └── CardAction
├── CardContent
└── CardFooter
```

## Size

Use `.Sm` to set the size of the card to small. The small size variant uses smaller spacing.

<!-- example:card-small min-h-96 -->

```csharp
Ui.Card.Sm.Class("mx-auto w-full max-w-xs")[
    Ui.CardHeader[
        Ui.CardTitle["Scheduled reports"],
        Ui.CardDescription["Weekly snapshots. No more manual exports."]
    ],
    Ui.CardContent[
        Ul.Class("grid gap-2 py-2 text-sm")[
            Li.Class("flex gap-2")[
                Lucide.ChevronRight.Class("mt-0.5 size-4 shrink-0 text-muted-foreground"),
                Span["Choose a schedule (daily, or weekly)."]
            ],
            Li.Class("flex gap-2")[
                Lucide.ChevronRight.Class("mt-0.5 size-4 shrink-0 text-muted-foreground"),
                Span["Send to channels or specific teammates."]
            ],
            Li.Class("flex gap-2")[
                Lucide.ChevronRight.Class("mt-0.5 size-4 shrink-0 text-muted-foreground"),
                Span["Include charts, tables, and key metrics."]
            ]
        ]
    ],
    Ui.CardFooter.Class("flex-col gap-2")[
        Ui.Button.Sm.Class("w-full")["Set up scheduled reports"],
        Ui.Button.Outline.Sm.Class("w-full")["See what's new"]
    ]
]
```

## Spacing

In addition to `.Size`, you can use the `--card-spacing` CSS variable to control the spacing between sections and the inset of card parts.

<!-- example:card-spacing min-h-[34rem] -->

```csharp
private readonly Answers _answers = new();
private string Spacing { get; set; } = "4";

protected override Component? Render()
{
    var spacingOptions = new[]
    {
        new { ClassName = "[--card-spacing:--spacing(4)]", Label = "16px", Value = "4" },
        new { ClassName = "[--card-spacing:--spacing(5)]", Label = "20px", Value = "5" },
        new { ClassName = "[--card-spacing:--spacing(6)]", Label = "24px", Value = "6" },
        new { ClassName = "[--card-spacing:--spacing(8)]", Label = "32px", Value = "8" },
    };
    var selectedSpacing = spacingOptions.First(option => option.Value == Spacing);

    return Div.Class("mx-auto grid w-full max-w-sm gap-4")[
        Ui.ToggleGroup.Bind(() => Spacing).Outline.Sm.Class("justify-center")[
            spacingOptions.Select(option => Ui.ToggleGroupItem.Key(option.Value).Value(option.Value)[option.Label])
        ],
        Ui.Card.Class(selectedSpacing.ClassName)[
            Ui.CardHeader[
                Ui.CardTitle["Login to your account"],
                Ui.CardDescription["Enter your email below to login to your account"],
                Ui.CardAction[
                    Ui.Button.Link["Sign Up"]
                ]
            ],
            Ui.CardContent[
                Form.Model(_answers).OnSubmit(_ => { })[
                    Div.Class("flex flex-col gap-6")[
                        Div.Class("grid gap-2")[
                            Ui.Label.For("email-spacing")["Email"],
                            Ui.Input.Bind(() => _answers.Email).Id("email-spacing").Type(InputType.Email).Placeholder("m@example.com")
                        ],
                        Div.Class("grid gap-2")[
                            Div.Class("flex items-center")[
                                Ui.Label.For("password-spacing")["Password"],
                                A.Href("#").Class("ml-auto inline-block text-sm underline-offset-4 hover:underline")[
                                    "Forgot your password?"
                                ]
                            ],
                            Ui.Input.Bind(() => _answers.Password).Id("password-spacing").Type(InputType.Password)
                        ]
                    ]
                ]
            ],
            Ui.CardFooter.Class("flex-col gap-2")[
                Ui.Button.Submit.Class("w-full")["Login"],
                Ui.Button.Outline.Class("w-full")["Login with Google"]
            ]
        ]
    ];
}

private sealed class Answers
{
    public string Email { get; set; } = "";

    public string Password { get; set; } = "";
}
```

Use negative margins with `-mx-(--card-spacing)` to make content go edge to edge while keeping it aligned with the card inset. When the edge-to-edge content sits above a footer, use `-mb-(--card-spacing)` on `CardContent` to remove the section gap.

<!-- example:card-edge-to-edge min-h-[24rem] -->

```csharp
Ui.Card.Class("mx-auto w-full max-w-sm")[
    Ui.CardHeader[
        Ui.CardTitle["Terms of Service"],
        Ui.CardDescription["Review the terms before accepting the agreement."]
    ],
    Ui.CardContent.Class("-mb-(--card-spacing)")[
        Div.Class("-mx-(--card-spacing) max-h-48 space-y-4 overflow-y-scroll border-t bg-muted/50 px-(--card-spacing) py-4 text-sm leading-relaxed")[
            P[
                "These terms govern your use of the workspace, including access to shared documents, project files, and collaboration tools."
            ],
            P[
                "You are responsible for the content you upload and for ensuring that your team has the appropriate permissions to view or edit it."
            ],
            P[
                "We may update features or limits as the service evolves. When those changes materially affect your workflow, we will notify your workspace administrators."
            ],
            P[
                "By continuing, you agree to keep your account credentials secure and to follow your organization's acceptable use policies."
            ]
        ]
    ],
    Ui.CardFooter.Class("justify-end gap-2")[
        Ui.Button.Outline["Decline"],
        Ui.Button["Accept"]
    ]
]
```

## Image

Add an image before the card header to create a card with an image.

<!-- example:card-image min-h-[32rem] -->

```csharp
Ui.Card.Class("relative mx-auto w-full max-w-sm pt-0")[
    Div.Class("absolute inset-0 z-30 aspect-video bg-black/35"),
    Img.Src("/img/person.svg").Alt("Event cover").Class("relative z-20 aspect-video w-full object-cover brightness-60 grayscale dark:brightness-40"),
    Ui.CardHeader[
        Ui.CardAction[
            Ui.Badge.Secondary["Featured"]
        ],
        Ui.CardTitle["Design systems meetup"],
        Ui.CardDescription["A practical talk on component APIs, accessibility, and shipping faster."]
    ],
    Ui.CardFooter[
        Ui.Button.Class("w-full")["View Event"]
    ]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Card

shadcn's `Card`: a `<div>`.

The `Card` component is the root container for card content.

| Step | Takes | |
|---|---|---|
| `.Size` | `.Sm` | shadcn's `size`; `default` when unset. |

### CardHeader

shadcn's `CardHeader`: a `<div>`.

The `CardHeader` component is used for a title, description, and optional action.

### CardTitle

shadcn's `CardTitle`: a `<div>`.

The `CardTitle` component is used for the card title.

### CardDescription

shadcn's `CardDescription`: a `<div>`.

The `CardDescription` component is used for helper text under the title.

### CardAction

shadcn's `CardAction`: a `<div>`.

The `CardAction` component places content in the top-right of the header (for example, a button or a badge).

### CardContent

shadcn's `CardContent`: a `<div>`.

The `CardContent` component is used for the main card body.

### CardFooter

shadcn's `CardFooter`: a `<div>`.

The `CardFooter` component is used for actions and secondary content at the bottom of the card.
