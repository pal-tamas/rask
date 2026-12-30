# Toggle

A two-state button that can be either on or off.

<!-- example:toggle-demo -->

```csharp
Ui.Toggle.Sm.Outline.Aria(("label", "Toggle bookmark"))[
    Lucide.Bookmark.Class("group-aria-pressed/toggle:fill-foreground"),
    "Bookmark"
]
```

## Usage

```csharp
Ui.Toggle["Toggle"]
```

It shows pressed at once, before the page has answered. One with an icon alone needs a name: `.Aria(("label", "Bold"))`.

## Outline

Use `.Outline` for an outline style.

<!-- example:toggle-outline -->

```csharp
Div.Class("flex flex-wrap items-center gap-2")[
    Ui.Toggle.Outline.Aria(("label", "Toggle italic"))[Lucide.Italic, "Italic"],
    Ui.Toggle.Outline.Aria(("label", "Toggle bold"))[Lucide.Bold, "Bold"]
]
```

## With Text

<!-- example:toggle-text -->

```csharp
Ui.Toggle.Aria(("label", "Toggle italic"))[Lucide.Italic, "Italic"]
```

## Size

Use `.Size` to change the size of the toggle.

<!-- example:toggle-sizes -->

```csharp
Div.Class("flex flex-wrap items-center gap-2")[
    Ui.Toggle.Outline.Sm.Aria(("label", "Toggle small"))["Small"],
    Ui.Toggle.Outline.Aria(("label", "Toggle default"))["Default"],
    Ui.Toggle.Outline.Lg.Aria(("label", "Toggle large"))["Large"]
]
```

## Disabled

<!-- example:toggle-disabled -->

```csharp
Div.Class("flex flex-wrap items-center gap-2")[
    Ui.Toggle.Disabled().Aria(("label", "Toggle disabled"))["Disabled"],
    Ui.Toggle.Outline.Disabled().Aria(("label", "Toggle disabled outline"))["Disabled"]
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Toggle

shadcn's `Toggle`: a button that stays pressed. `Ui.Toggle.Bind(() => r.Bold)[Lucide.Bold]`.

| Step | Takes | |
|---|---|---|
| `.Variant` | `.Outline` | Its colours. |
| `.Size` | `.Sm` `.Lg` | How tall it is. |
| `.Pressed` | `bool` | Whether it is pressed at first. |
| `.Disabled` | `bool` | Whether it takes no input. |
| `.Name` | `string` | What it is posted under, in a form of the browser's own. |
| `.Bind` | `Expression<Func<T>>` | The member it reads and writes. |
| `.Validate` | `Validator<T>` | A rule for the member, run when its value arrives. |
| `.AfterBind` | `Callback<T>` | Runs after the member was written. |
| `.Value` | `T` | What it holds, where the page keeps it. |
| `.OnChange` | `Callback<T>` | Runs with the new value, where the page keeps it. |
