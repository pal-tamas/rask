# Calendar

A calendar component that allows users to select a date or a range of dates.

<!-- example:calendar-demo min-h-96 -->

```csharp
private DateOnly? ChosenDate { get; set; } = Clock.Today;

protected override Component? Render() =>
    Ui.Calendar.Bind(() => ChosenDate).Class("rounded-lg border").Dropdown();
```

## Usage

```csharp
private DateOnly? ChosenDate { get; set; } = Clock.Today;

protected override Component? Render() =>
    Ui.Calendar.Bind(() => ChosenDate).Class("rounded-lg border");
```

Written inside a `Ui.DatePicker` it is the one that opens: `Ui.DatePicker.Bind(() => r.Born)[Ui.Calendar.Dropdown()]`.

## About

A day is a `DateOnly`, the same in every time zone. Today is the reader's.

## Date Picker

You can use the `Calendar` component to build a date picker. See the [Date Picker](date-picker.md) page for more information.

## Selected Date (With TimeZone)

**Why client-side?**

## Basic

A basic calendar component. We used `.Class("rounded-lg border")` to style the calendar.

<!-- example:calendar-basic min-h-96 -->

```csharp
Ui.Calendar.Class("rounded-lg border")
```

## Range Calendar

<!-- example:calendar-range min-h-[36rem] md:min-h-96 -->

```csharp
private DateRange? DateRange { get; set; } = DateRange.Create(new DateOnly(Clock.Today.Year, 1, 12), new DateOnly(Clock.Today.Year, 1, 12).AddDays(30));

protected override Component? Render() =>
    Ui.Calendar.Bind(() => DateRange).NumberOfMonths(2).Class("rounded-lg border");
```

Bound to a `DateRange` it picks two ends: the first press begins the range, the second ends it.

## Month and Year Selector

Use `.Dropdown()` to show month and year dropdowns.

<!-- example:calendar-caption min-h-96 -->

```csharp
Ui.Calendar.Dropdown().Class("rounded-lg border")
```

## Presets

<!-- example:calendar-presets min-h-[650px] -->

```csharp
private DateOnly? ChosenDate { get; set; } = new DateOnly(Clock.Today.Year, 2, 12);

protected override Component? Render() =>
    Ui.Card.Sm.Class("mx-auto w-fit max-w-[300px]")[
        Ui.CardContent[
            Ui.Calendar.Bind(() => ChosenDate).FixedWeeks().Class("p-0 [--cell-size:--spacing(9.5)]")
        ],
        Ui.CardFooter.Class("flex flex-wrap gap-2 border-t")[
            new[]
            {
                new { Label = "Today", Value = 0 },
                new { Label = "Tomorrow", Value = 1 },
                new { Label = "In 3 days", Value = 3 },
                new { Label = "In a week", Value = 7 },
                new { Label = "In 2 weeks", Value = 14 },
            }.Select(preset => Ui.Button.Key(preset.Value).Outline.Sm.Class("flex-1").OnClick(() =>
            {
                var newDate = Clock.Today.AddDays(preset.Value);
                ChosenDate = newDate;
            })[
                preset.Label
            ])
        ]
    ];
```

## Date and Time Picker

<!-- example:calendar-time min-h-[600px] -->

```csharp
private DateOnly? ChosenDate { get; set; } = new DateOnly(Clock.Today.Year, Clock.Today.Month, 12);

protected override Component? Render() =>
    Ui.Card.Sm.Class("mx-auto w-fit")[
        Ui.CardContent[Ui.Calendar.Bind(() => ChosenDate).Class("p-0")],
        Ui.CardFooter.Class("border-t bg-card")[
            Ui.FieldGroup[
                Ui.Field[
                    Ui.FieldLabel.For("time-from")["Start Time"],
                    Ui.InputGroup[
                        Ui.InputGroupInput.Value("10:30:00").Id("time-from").Type(InputType.Time).Class("appearance-none [&::-webkit-calendar-picker-indicator]:hidden [&::-webkit-calendar-picker-indicator]:appearance-none"),
                        Ui.InputGroupAddon[Lucide.Clock2.Class("text-muted-foreground")]
                    ]
                ],
                Ui.Field[
                    Ui.FieldLabel.For("time-to")["End Time"],
                    Ui.InputGroup[
                        Ui.InputGroupInput.Value("12:30:00").Id("time-to").Type(InputType.Time).Class("appearance-none [&::-webkit-calendar-picker-indicator]:hidden [&::-webkit-calendar-picker-indicator]:appearance-none"),
                        Ui.InputGroupAddon[Lucide.Clock2.Class("text-muted-foreground")]
                    ]
                ]
            ]
        ]
    ];
```

## Booked dates

<!-- example:calendar-booked-dates min-h-96 -->

```csharp
private DateOnly? ChosenDate { get; set; } = new DateOnly(Clock.Today.Year, 1, 6);

protected override Component? Render()
{
    var bookedDates = Enumerable.Range(0, 15).Select(i => new DateOnly(Clock.Today.Year, 1, 12 + i)).ToArray();

    return Ui.Card.Class("mx-auto w-fit p-0")[
        Ui.CardContent.Class("p-0")[
            Ui.Calendar.Bind(() => ChosenDate).Unavailable(bookedDates).Class("[&_td[data-disabled]>button]:line-through [&_td[data-disabled]]:opacity-100")
        ]
    ];
}
```

## Custom Cell Size

<!-- example:calendar-custom-days -->

```csharp
private DateRange? Range { get; set; } = DateRange.Create(new DateOnly(Clock.Today.Year, 12, 8), new DateOnly(Clock.Today.Year, 12, 18));

protected override Component? Render() =>
    Ui.Card.Class("mx-auto w-fit p-0")[
        Ui.CardContent.Class("p-0")[
            Ui.Calendar.Bind(() => Range).Dropdown().Class("[--cell-size:--spacing(10)] md:[--cell-size:--spacing(12)]")
                .DayButton(day => Ui.CalendarDayButton[$"{day.Day}", Span[day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? "$120" : "$100"]])
        ]
    ];
```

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

<!-- example:calendar-week-numbers min-h-96 -->

```csharp
private DateOnly? ChosenDate { get; set; } = new DateOnly(Clock.Today.Year, 1, 12);

protected override Component? Render() =>
    Ui.Card.Class("mx-auto w-fit p-0")[
        Ui.CardContent.Class("p-0")[Ui.Calendar.Bind(() => ChosenDate).ShowWeekNumber()]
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
| `.DayButton` | `Func<DateOnly, Component?>?` | What a day of the month is drawn as, where that is more than its number: `.DayButton(day => Ui.CalendarDayButton[$"{day.Day}", Span[PriceOf(day)]])`. |
| `.Bind` | `Expression<Func<T>>` | The member it reads and writes. |
| `.Validate` | `Validator<T>` | A rule for the member, run when its value arrives. |
| `.AfterBind` | `Callback<T>` | Runs after the member was written. |
| `.Value` | `T` | What it holds, where the page keeps it. |
| `.OnChange` | `Callback<T>` | Runs with the new value, where the page keeps it. |
| `.Disabled` | `bool` | Whether it takes no input. |

### CalendarDayButton

shadcn's `CalendarDayButton`.

| Step | Takes | |
|---|---|---|
| `.Type` | `.Submit` `.Reset` | What pressing it does to the form it is in. |
| `.Disabled` | `bool` | Whether it is disabled, so the browser refuses the press. |
| `.Variant` | `.Default` `.Outline` `.Secondary` `.Ghost` `.Destructive` `.Link` | shadcn's `variant`; `default` when unset. |
| `.Size` | `.Xs` `.Sm` `.Lg` `.Icon` `.IconXs` `.IconSm` `.IconLg` | shadcn's `size`; `default` when unset. |
