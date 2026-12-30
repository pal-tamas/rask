# Spinner

An indicator that can be used to show a loading state.

<!-- example:spinner-demo -->

```csharp
Div.Class("flex w-full max-w-xs flex-col gap-4 [--radius:1rem]")[
    Ui.Item.Muted[
        Ui.ItemMedia[Ui.Spinner],
        Ui.ItemContent[
            Ui.ItemTitle.Class("line-clamp-1")["Processing payment..."]
        ],
        Ui.ItemContent.Class("flex-none justify-end")[
            Span.Class("text-sm tabular-nums")["$100.00"]
        ]
    ]
]
```

## Usage

```csharp
Ui.Spinner
```

## Customization

You can replace the default spinner icon with any other icon by editing the `Spinner` component.

<!-- example:spinner-custom -->

```csharp
protected override Component? Render() =>
    Div.Class("flex items-center gap-4")[Spinner()];

private Component Spinner() =>
    Lucide.Loader.Role("status").Class("size-4 animate-spin").Aria("label", "Loading");
```

## Size

Use the `size-*` utility class to change the size of the spinner.

<!-- example:spinner-size -->

```csharp
Div.Class("flex items-center gap-6")[
    Ui.Spinner.Class("size-3"),
    Ui.Spinner.Class("size-4"),
    Ui.Spinner.Class("size-6"),
    Ui.Spinner.Class("size-8")
]
```

## Button

Add a spinner to a button to indicate a loading state.

<!-- example:spinner-button -->

```csharp
Div.Class("flex flex-col items-center gap-4")[
    Ui.Button.Sm.Disabled()[Ui.Spinner, "Loading..."],
    Ui.Button.Outline.Sm.Disabled()[Ui.Spinner, "Please wait"],
    Ui.Button.Secondary.Sm.Disabled()[Ui.Spinner, "Processing"]
]
```

Before the words or after them: the button spaces it by where it stands.

## Badge

Add a spinner to a badge to indicate a loading state.

<!-- example:spinner-badge -->

```csharp
Div.Class("flex items-center gap-4 [--radius:1.2rem]")[
    Ui.Badge[Ui.Spinner, "Syncing"],
    Ui.Badge.Secondary[Ui.Spinner, "Updating"],
    Ui.Badge.Outline[Ui.Spinner, "Processing"]
]
```

Before the words or after them.

## Input Group

<!-- example:spinner-input-group -->

```csharp
Div.Class("flex w-full max-w-md flex-col gap-4")[
    Ui.InputGroup[
        Ui.InputGroupInput.Placeholder("Send a message...").Disabled(),
        Ui.InputGroupAddon.InlineEnd[Ui.Spinner]
    ],
    Ui.InputGroup[
        Ui.InputGroupTextarea.Placeholder("Send a message...").Disabled(),
        Ui.InputGroupAddon.BlockEnd[
            Ui.Spinner,
            " Validating...",
            Ui.InputGroupButton.Default.Class("ml-auto")[
                Lucide.ArrowUp,
                Span.Class("sr-only")["Send"]
            ]
        ]
    ]
]
```

## Empty

<!-- example:spinner-empty -->

```csharp
Ui.Empty.Class("w-full")[
    Ui.EmptyHeader[
        Ui.EmptyMedia.Icon[Ui.Spinner],
        Ui.EmptyTitle["Processing your request"],
        Ui.EmptyDescription["Please wait while we process your request. Do not refresh the page."]
    ],
    Ui.EmptyContent[
        Ui.Button.Outline.Sm["Cancel"]
    ]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Spinner

Something is on its way: a turning mark, which assistive tech calls loading.
