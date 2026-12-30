# Calendar

A calendar component that allows users to select a date or a range of dates.

<!-- example:calendar-demo -->

```csharp
private DateOnly? Day { get; set; } = Clock.Today;

protected override Component? Render() =>
    Ui.Calendar.Bind(() => Day).Dropdown().Class("rounded-lg border");
```

## Usage

```csharp
private DateOnly? ChosenDate { get; set; } = Clock.Today;

protected override Component? Render() =>
    Ui.Calendar.Bind(() => ChosenDate).Class("rounded-lg border");
```

Written inside a `Ui.DatePicker` it is the one that opens: `Ui.DatePicker.Bind(() => r.Born)[Ui.Calendar.Dropdown()]`.

## Date Picker

You can use the `Calendar` component to build a date picker. See the [Date Picker](date-picker.md) page for more information.

## Selected Date (With TimeZone)

**Why client-side?**

## Basic

A basic calendar component. We used `.Class("rounded-lg border")` to style the calendar.

<!-- example:calendar-basic -->

```csharp
protected override Component? Render() =>
    Ui.Calendar.Class("rounded-lg border");
```

## Range Calendar

<!-- example:calendar-range -->

```csharp
private DateRange? Days { get; set; } = DateRange.Create(new DateOnly(Clock.Today.Year, 1, 12), new DateOnly(Clock.Today.Year, 2, 11));

protected override Component? Render() =>
    Ui.Calendar.Bind(() => Days).NumberOfMonths(2).Class("rounded-lg border");
```

## Month and Year Selector

Use `.Dropdown()` to show month and year dropdowns.

<!-- example:calendar-caption -->

```csharp
protected override Component? Render() =>
    Ui.Calendar.Dropdown().Class("rounded-lg border");
```

## Presets

<!-- example:calendar-presets -->

```csharp
private static readonly (string Label, int Days)[] Presets = [("Today", 0), ("Tomorrow", 1), ("In 3 days", 3), ("In a week", 7), ("In 2 weeks", 14)];

private DateOnly? Day { get; set; } = new(Clock.Today.Year, 2, 12);

protected override Component? Render() =>
    Ui.Card.Sm.Class("mx-auto w-fit max-w-[300px]")[
        Ui.CardContent[
            Ui.Calendar.Bind(() => Day).FixedWeeks().Class("p-0 [--cell-size:--spacing(9.5)]")
        ],
        Ui.CardFooter.Class("flex flex-wrap gap-2 border-t")[
            Presets.Select(preset => Ui.Button.Key(preset.Days).Outline.Sm.Class("flex-1").OnClick(() => { Day = Clock.Today.AddDays(preset.Days); })[preset.Label])
        ]
    ];
```

## Date and Time Picker

<!-- example:calendar-time -->

```csharp
private TimeOnly From { get; set; } = new(10, 30);

private TimeOnly To { get; set; } = new(12, 30);

private DateOnly? Day { get; set; } = new(Clock.Today.Year, Clock.Today.Month, 12);

protected override Component? Render() =>
    Ui.Card.Sm.Class("mx-auto w-fit")[
        Ui.CardContent[Ui.Calendar.Bind(() => Day).Class("p-0")],
        Ui.CardFooter.Class("border-t bg-card")[
            Ui.FieldGroup[
                Ui.Field[Ui.FieldLabel["Start Time"], Ui.InputGroup[Ui.InputGroupInput.Bind(() => From), Ui.InputGroupAddon[Lucide.Clock]]],
                Ui.Field[Ui.FieldLabel["End Time"], Ui.InputGroup[Ui.InputGroupInput.Bind(() => To), Ui.InputGroupAddon[Lucide.Clock]]]
            ]
        ]
    ];
```

## Booked dates

<!-- example:calendar-booked-dates -->

```csharp
private static readonly DateOnly[] Booked = [.. Enumerable.Range(12, 15).Select(day => new DateOnly(Clock.Today.Year, 1, day))];

private DateOnly? Day { get; set; } = new(Clock.Today.Year, 1, 6);

protected override Component? Render() =>
    Ui.Card.Class("mx-auto w-fit p-0")[
        Ui.CardContent.Class("p-0")[
            Ui.Calendar.Bind(() => Day).Unavailable(Booked).Class("[&_td[data-disabled]_button]:line-through [&_td[data-disabled]]:opacity-100")
        ]
    ];
```

## Custom Cell Size

You can customize the size of calendar cells using the `--cell-size` CSS variable. You can also make it responsive by using breakpoint-specific values:

```csharp
private DateOnly? ChosenDate { get; set; }

protected override Component? Render() =>
    Ui.Calendar.Bind(() => ChosenDate).Class("rounded-lg border [--cell-size:--spacing(11)] md:[--cell-size:--spacing(12)]");
```

Or use fixed values:

```csharp
private DateOnly? ChosenDate { get; set; }

protected override Component? Render() =>
    Ui.Calendar.Bind(() => ChosenDate).Class("rounded-lg border [--cell-size:2.75rem] md:[--cell-size:3rem]");
```

## Week Numbers

Use `showWeekNumber` to show week numbers.

<!-- example:calendar-week-numbers -->

```csharp
private DateOnly? Day { get; set; } = new(Clock.Today.Year, 1, 12);

protected override Component? Render() =>
    Ui.Card.Class("mx-auto w-fit p-0")[
        Ui.CardContent.Class("p-0")[
            Ui.Calendar.Bind(() => Day).ShowWeekNumber()
        ]
    ];
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### Calendar

shadcn's `Calendar`, holding the day picked in it by itself. `Ui.Calendar.Bind(() => r.Day)` writes it to a member.

| Step | Takes | |
|---|---|---|
| `.Min` | `DateOnly` | The first day that can be picked. |
| `.Max` | `DateOnly` | The last day that can be picked. |
| `.Unavailable` | `IReadOnlyCollection<DateOnly>` | Days that can't be picked. |
| `.Month` | `DateOnly` | A day of the month it opens on while nothing is chosen; today's when unset. |
| `.NumberOfMonths` | `int` | How many months are drawn beside each other. |
| `.Dropdown` | `bool` | Whether the month and the year are chosen from lists: for a day far away, such as a date of birth. |
| `.ShowOutsideDays` | `bool` | Whether the days of the months around are drawn. They are. |
| `.ShowWeekNumber` | `bool` | Whether each week is numbered. |
| `.FixedWeeks` | `bool` | Whether every month is six weeks tall, so nothing under it moves. |
| `.Bind` | `Expression<Func<T>>` | The member it reads and writes. |
| `.Validate` | `Validator<T>` | A rule for the member, run when its value arrives. |
| `.AfterBind` | `Callback<T>` | Runs after the member was written. |
| `.Value` | `T` | What it holds, where the page keeps it. |
| `.OnChange` | `Callback<T>` | Runs with the new value, where the page keeps it. |
| `.Disabled` | `bool` | Whether it takes no input. |
