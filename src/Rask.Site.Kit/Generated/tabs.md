# Tabs

A set of layered sections of content—known as tab panels—that are displayed one at a time.

<!-- example:tabs-demo min-h-96 -->

```csharp
Ui.Tabs.Value("overview").Class("w-[400px]")[
    Ui.TabsList[
        Ui.TabsTrigger.Value("overview")["Overview"],
        Ui.TabsTrigger.Value("analytics")["Analytics"],
        Ui.TabsTrigger.Value("reports")["Reports"],
        Ui.TabsTrigger.Value("settings")["Settings"]
    ],
    Ui.TabsContent.Value("overview")[
        Ui.Card[
            Ui.CardHeader[
                Ui.CardTitle["Overview"],
                Ui.CardDescription[
                    "View your key metrics and recent project activity. Track progress across all your active projects."
                ]
            ],
            Ui.CardContent.Class("text-sm text-muted-foreground")["You have 12 active projects and 3 pending tasks."]
        ]
    ],
    Ui.TabsContent.Value("analytics")[
        Ui.Card[
            Ui.CardHeader[
                Ui.CardTitle["Analytics"],
                Ui.CardDescription[
                    "Track performance and user engagement metrics. Monitor trends and identify growth opportunities."
                ]
            ],
            Ui.CardContent.Class("text-sm text-muted-foreground")["Page views are up 25% compared to last month."]
        ]
    ],
    Ui.TabsContent.Value("reports")[
        Ui.Card[
            Ui.CardHeader[
                Ui.CardTitle["Reports"],
                Ui.CardDescription["Generate and download your detailed reports. Export data in multiple formats for analysis."]
            ],
            Ui.CardContent.Class("text-sm text-muted-foreground")["You have 5 reports ready and available to export."]
        ]
    ],
    Ui.TabsContent.Value("settings")[
        Ui.Card[
            Ui.CardHeader[
                Ui.CardTitle["Settings"],
                Ui.CardDescription["Manage your account preferences and options. Customize your experience to fit your needs."]
            ],
            Ui.CardContent.Class("text-sm text-muted-foreground")["Configure notifications, security, and themes."]
        ]
    ]
]
```

## Usage

```csharp
Ui.Tabs.Value("account").Class("w-[400px]")[
    Ui.TabsList[
        Ui.TabsTrigger.Value("account")["Account"],
        Ui.TabsTrigger.Value("password")["Password"]
    ],
    Ui.TabsContent.Value("account")["Make changes to your account here."],
    Ui.TabsContent.Value("password")["Change your password here."]
]
```

Choosing is the browser's: no round trip, and the arrows, Home and End walk the list. `Bind` or `OnChange` hears which tab it is; with neither, the page isn't told. With no `Value` the first tab is shown.

## Composition

Use the following composition to build `Tabs`:

```text
Tabs
├── TabsList
│   ├── TabsTrigger
│   └── TabsTrigger
├── TabsContent
└── TabsContent
```

## Line

Use `.Line` on `TabsList` for a line style.

<!-- example:tabs-line -->

```csharp
Ui.Tabs.Value("overview")[
    Ui.TabsList.Line[
        Ui.TabsTrigger.Value("overview")["Overview"],
        Ui.TabsTrigger.Value("analytics")["Analytics"],
        Ui.TabsTrigger.Value("reports")["Reports"]
    ]
]
```

## Vertical

Use `.Vertical` for vertical tabs.

<!-- example:tabs-vertical -->

```csharp
Ui.Tabs.Value("account").Vertical[
    Ui.TabsList[
        Ui.TabsTrigger.Value("account")["Account"],
        Ui.TabsTrigger.Value("password")["Password"],
        Ui.TabsTrigger.Value("notifications")["Notifications"]
    ]
]
```

## Disabled

<!-- example:tabs-disabled -->

```csharp
Ui.Tabs.Value("home")[
    Ui.TabsList[
        Ui.TabsTrigger.Value("home")["Home"],
        Ui.TabsTrigger.Value("settings").Disabled()["Disabled"]
    ]
]
```

## Icons

<!-- example:tabs-icons -->

```csharp
Ui.Tabs.Value("preview")[
    Ui.TabsList[
        Ui.TabsTrigger.Value("preview")[Lucide.AppWindow, "Preview"],
        Ui.TabsTrigger.Value("code")[Lucide.Code, "Code"]
    ]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Tabs

shadcn's `Tabs`: panels one of which is shown, and the list to choose it from.

| Step | Takes | |
|---|---|---|
| `.Value` | `string` | The tab shown, by its `Value`. |
| `.Bind` | `Expression<Func<string>>` | The member that holds the chosen tab's `Value`. |
| `.Live` | `bool` | With `Bind`: tells the page at once, not with the reader's next action. |
| `.OnChange` | `Callback<string>` | Runs with the chosen tab's `Value`. |
| `.Orientation` | `.Vertical` | Whether the tabs stand over the panels, or, `.Vertical`, beside them. `horizontal` when unset. |

### TabsList

shadcn's `TabsList`: the row, or the column, of tabs.

| Step | Takes | |
|---|---|---|
| `.Variant` | `.Line` | How it is drawn: `.Line` underlines the chosen tab in place of a filled one. `default` when unset. |

### TabsTrigger

shadcn's `TabsTrigger`: a tab, which shows the content of the same `Value`.

| Step | Takes | |
|---|---|---|
| `.Value` | `string` | What the tab and its content are called. |
| `.Disabled` | `bool` | Whether it can't be chosen. |

### TabsContent

shadcn's `TabsContent`: what the tab of the same `Value` shows.

| Step | Takes | |
|---|---|---|
| `.Value` | `string` | What the content and its tab are called. |
