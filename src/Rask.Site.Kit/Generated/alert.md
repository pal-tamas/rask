# Alert

Displays a callout for user attention.

<!-- example:alert-demo sm:min-h-72 p-6 -->

```csharp
Div.Class("grid w-full max-w-md items-start gap-4")[
    Ui.Alert[
        Lucide.CheckCircle2,
        Ui.AlertTitle["Payment successful"],
        Ui.AlertDescription["Your payment of $29.99 has been processed. A receipt has been sent to your email address."]
    ],
    Ui.Alert[
        Lucide.Info,
        Ui.AlertTitle["New feature available"],
        Ui.AlertDescription["We've added dark mode support. You can enable it in your account settings."]
    ]
]
```

## Usage

```csharp
Ui.Alert[
    Lucide.Info,
    Ui.AlertTitle["Heads up!"],
    Ui.AlertDescription["You can add components and dependencies to your app using the cli."],
    Ui.AlertAction[
        Ui.Button.Outline["Enable"]
    ]
]
```

## Composition

Use the following composition to build an `Alert`:

```text
Alert
├── Icon
├── AlertTitle
├── AlertDescription
└── AlertAction
```

## Basic

A basic alert with an icon, title and description.

<!-- example:alert-basic sm:min-h-72 p-6 -->

```csharp
Ui.Alert.Class("max-w-md")[
    Lucide.CheckCircle2,
    Ui.AlertTitle["Account updated successfully"],
    Ui.AlertDescription["Your profile information has been saved. Changes will be reflected immediately."]
]
```

## Destructive

Use `.Destructive` to create a destructive alert.

<!-- example:alert-destructive sm:min-h-72 p-6 -->

```csharp
Ui.Alert.Destructive.Class("max-w-md")[
    Lucide.AlertCircle,
    Ui.AlertTitle["Payment failed"],
    Ui.AlertDescription["Your payment could not be processed. Please check your payment method and try again."]
]
```

## Action

Use `AlertAction` to add a button or other action element to the alert.

<!-- example:alert-action sm:min-h-72 p-6 -->

```csharp
Ui.Alert.Class("max-w-md")[
    Ui.AlertTitle["Dark mode is now available"],
    Ui.AlertDescription["Enable it under your profile settings to get started."],
    Ui.AlertAction[
        Ui.Button.Xs["Enable"]
    ]
]
```

## Custom Colors

You can customize the alert colors by adding custom classes such as `bg-amber-50 dark:bg-amber-950` to the `Alert` component.

<!-- example:alert-colors sm:min-h-72 p-6 -->

```csharp
Ui.Alert.Class("max-w-md border-amber-200 bg-amber-50 text-amber-900 dark:border-amber-900 dark:bg-amber-950 dark:text-amber-50")[
    Lucide.AlertTriangle,
    Ui.AlertTitle["Your subscription will expire in 3 days."],
    Ui.AlertDescription["Renew now to avoid service interruption or upgrade to a paid plan to continue using the service."]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Alert

shadcn's `Alert`: a `<div>`.

The `Alert` component displays a callout for user attention.

| Step | Takes | |
|---|---|---|
| `.Variant` | `.Destructive` | shadcn's `variant`; `default` when unset. |

### AlertTitle

shadcn's `AlertTitle`: a `<div>`.

The `AlertTitle` component displays the title of the alert.

### AlertDescription

shadcn's `AlertDescription`: a `<div>`.

The `AlertDescription` component displays the description or content of the alert.

### AlertAction

shadcn's `AlertAction`: a `<div>`.

The `AlertAction` component displays an action element (like a button) positioned absolutely in the top-right corner of the alert.
