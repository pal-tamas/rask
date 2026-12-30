# Slider

An input where the user selects a value from within a given range.

<!-- example:slider-demo -->

```csharp
Ui.Slider.Value(75).Max(100).Step(1).Class("mx-auto w-full max-w-xs")
```

## Usage

```csharp
Ui.Slider.Value(33).Max(100).Step(1)
```

Where it is not bound the browser keeps where it stands, and a plain form posts it under its `Name`.

## Range

Use an array with two values for a range slider.

<!-- example:slider-range -->

```csharp
Ui.Slider.Value(25, 50).Max(100).Step(5).Class("mx-auto w-full max-w-xs")
```

## Multiple Thumbs

Use an array with multiple values for multiple thumbs.

<!-- example:slider-multiple -->

```csharp
Ui.Slider.Value(10, 20, 70).Max(100).Step(10).Class("mx-auto w-full max-w-xs")
```

## Vertical

Use `.Vertical` for a vertical slider.

<!-- example:slider-vertical -->

```csharp
Div.Class("mx-auto flex w-full max-w-xs items-center justify-center gap-6")[
    Ui.Slider.Value(50).Max(100).Step(1).Vertical.Class("h-40"),
    Ui.Slider.Value(25).Max(100).Step(1).Vertical.Class("h-40")
]
```

## Controlled

<!-- example:slider-controlled -->

```csharp
private double[] Temperature { get; set; } = [0.3, 0.7];

protected override Component? Render() =>
    Div.Class("mx-auto grid w-full max-w-xs gap-3")[
        Div.Class("flex items-center justify-between gap-2")[
            Ui.Label.For("slider-demo-temperature")["Temperature"],
            Span.Class("text-sm text-muted-foreground")[string.Join(", ", Temperature)]
        ],
        Ui.Slider.Bind(() => Temperature).Live().Id("slider-demo-temperature").Min(0).Max(1).Step(0.1)
    ];
```

## Disabled

Use `.Disabled` to disable the slider.

<!-- example:slider-disabled -->

```csharp
Ui.Slider.Value(50).Max(100).Step(1).Disabled().Class("mx-auto w-full max-w-xs")
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Slider

shadcn's `Slider`: a number picked along a track, or several. Inside `Ui.Field.Bind(…)` it takes the field's member.

| Step | Takes | |
|---|---|---|
| `.Min` | `double` | The least it can be; 0 when unset. |
| `.Max` | `double` | The most it can be; 100 when unset. |
| `.Step` | `double` | How far apart its values are; 1 when unset. |
| `.Orientation` | `.Horizontal` `.Vertical` | Whether it lies or stands. |
| `.Value` | `double[]` | Where its thumbs stand at first, one for each. |
| `.Disabled` | `bool` | Whether it takes no input. |
| `.Name` | `string` | What it is posted under, in a form of the browser's own. |
| `.Live` | `bool` | Whether the member hears every step of a thumb on its way. |
| `.Bind` | `Expression<Func<T>>` | The member it reads and writes. |
| `.Validate` | `Validator<T>` | A rule for the member, run when its value arrives. |
| `.AfterBind` | `Callback<T>` | Runs after the member was written. |
| `.OnChange` | `Callback<T>` | Runs with the new value, where the page keeps it. |
