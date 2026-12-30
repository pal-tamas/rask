# Progress

Displays an indicator showing the completion progress of a task, typically displayed as a progress bar.

<!-- example:progress-demo -->

```csharp
private int ChosenProgress { get; set; } = 13;

protected override Component? Render() =>
    Ui.Progress.Value(ChosenProgress).Class("w-[60%]");

protected override async Task OnMount()
{
    await Task.Delay(500);
    ChosenProgress = 66;
}
```

## Usage

```csharp
Ui.Progress.Value(33)
```

With no `Value` it says only that something is going on.

### With label and value

Use `ProgressLabel` and `ProgressValue` to add a label and value display.

```csharp
Ui.Progress.Value(56).Class("w-full max-w-sm")[
    Ui.ProgressLabel["Upload progress"],
    Ui.ProgressValue
]
```

```text
Progress
├── ProgressLabel
├── ProgressValue
└── ProgressTrack
    └── ProgressIndicator
```

## Label

Use `ProgressLabel` and `ProgressValue` to add a label and value display.

<!-- example:progress-label -->

```csharp
Ui.Progress.Value(56).Class("w-full max-w-sm")[
    Ui.ProgressLabel["Upload progress"],
    Ui.ProgressValue
]
```

## Controlled

A progress bar that can be controlled by a slider.

<!-- example:progress-controlled -->

```csharp
private int Value { get; set; } = 50;

protected override Component? Render() =>
    Div.Class("flex w-full max-w-sm flex-col gap-4")[
        Ui.Progress.Value(Value).Class("w-full"),
        Ui.Slider.Bind(() => Value).Live().Min(0).Max(100).Step(1)
    ];
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Progress

shadcn's `Progress`: how much of something is done, from 0 to `Max`.

| Step | Takes | |
|---|---|---|
| `.Value` | `double` | How much is done. |
| `.Max` | `double` | What all of it is; 100 when unset. |

### ProgressTrack

shadcn's `ProgressTrack`: a `<div>`.

### ProgressIndicator

shadcn's `ProgressIndicator`: a `<div>`.

### ProgressLabel

shadcn's `ProgressLabel`: a `<span>`.

### ProgressValue

shadcn's `ProgressValue`: how much is done, in per cent, or the words written inside.
