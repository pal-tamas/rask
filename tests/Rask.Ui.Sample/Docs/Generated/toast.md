# Toast

A succinct message that is displayed temporarily.

<!-- example:toast-demo -->

```csharp
protected override Component? Render() =>
    Ui.Button.Outline.OnClick(ShowToast)["Show Toast"];

private void ShowToast()
{
    Toast.Show("Sunday, December 3 at 9:00 AM").Heading("Event created").Action("Undo", () => { });
}
```

## Types

<!-- example:toast-types -->

```csharp
Div.Class("flex flex-wrap gap-2")[
    Ui.Button.Outline.OnClick(() => { Toast.Show("Event has been created."); })["Default"],
    Ui.Button.Outline.OnClick(() => { Toast.Success("Event has been created."); })["Success"],
    Ui.Button.Outline.OnClick(() => { Toast.Info("Arrive 10 minutes before the event."); })["Info"],
    Ui.Button.Outline.OnClick(() => { Toast.Warning("The event cannot start before 8:00 AM."); })["Warning"],
    Ui.Button.Outline.OnClick(() => { Toast.Error("The event could not be created."); })["Error"]
]
```

## Promise

Use `Toast.Promise` to update one toast as an asynchronous task moves through
loading, success, and error states.

<!-- example:toast-promise -->

```csharp
protected override Component? Render() =>
    Ui.Button.Outline.OnClick(ShowToast)["Create Event"];

private async Task ShowToast()
{
    await Toast.Promise(Create(), "Creating event…", data => $"{data.Name} created.", "Could not create event.");
}

private static async Task<Data> Create()
{
    await Task.Delay(2000);
    return new("Event");
}

private sealed record Data(string Name);
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### ToastViewport

shadcn's `ToastViewport`: the corner the toasts stand in. The browser lays them behind each other and opens them out under the pointer.

### Toast

shadcn's `Toast`: a `<div>`.

### ToastContent

shadcn's `ToastContent`: a `<div>`.

### ToastTitle

shadcn's `ToastTitle`: a `<h2>`.

### ToastDescription

shadcn's `ToastDescription`: a `<p>`.

### ToastAction

shadcn's `ToastAction`.

| Step | Takes | |
|---|---|---|
| `.Type` | `.Submit` `.Reset` | What pressing it does to the form it is in. |
| `.Disabled` | `bool` | Whether it is disabled, so the browser refuses the press. |
| `.Variant` | `.Default` `.Outline` `.Secondary` `.Ghost` `.Destructive` `.Link` | shadcn's `variant`; `default` when unset. |
| `.Size` | `.Xs` `.Sm` `.Lg` `.Icon` `.IconXs` `.IconSm` `.IconLg` | shadcn's `size`; `default` when unset. |

### ToastClose

shadcn's `ToastClose`.

| Step | Takes | |
|---|---|---|
| `.Type` | `.Submit` `.Reset` | What pressing it does to the form it is in. |
| `.Disabled` | `bool` | Whether it is disabled, so the browser refuses the press. |
| `.Variant` | `.Default` `.Outline` `.Secondary` `.Ghost` `.Destructive` `.Link` | shadcn's `variant`; `default` when unset. |
| `.Size` | `.Xs` `.Sm` `.Lg` `.Icon` `.IconXs` `.IconSm` `.IconLg` | shadcn's `size`; `default` when unset. |

### Toaster

shadcn's `Toaster`: where the app's toasts are shown. Once, in the layout; a toast is said with `Toast.Show("…")`, from anywhere.

| Step | Takes | |
|---|---|---|
| `.Timeout` | `TimeSpan` | How long a toast that doesn't say so itself is shown; five seconds when unset. Zero keeps each until it is closed. |
| `.Limit` | `int` | How many are seen at once; three when unset. The ones before them are there again as those go. |
