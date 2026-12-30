# Date Picker

A date picker component with range and presets.

<!-- example:date-picker-demo -->

```csharp
protected override Component? Render() =>
    Ui.DatePicker.Class("w-[212px]");
```

## Usage

```csharp
private DateOnly? ChosenDate { get; set; }

protected override Component? Render() =>
    Ui.Popover[
        Ui.PopoverTrigger[
            Ui.Button.Outline.Class("justify-start text-left font-normal data-[empty=true]:text-muted-foreground").Data("empty", (ChosenDate is null) ? "true" : "false")[
                Lucide.Calendar,
                ChosenDate is not null ? $"{ChosenDate:MMMM d, yyyy}" : (Component)Span["Pick a date"]
            ]
        ],
        Ui.PopoverContent.Class("w-auto p-0")[Ui.Calendar.Bind(() => ChosenDate)]
    ];
```

## Composition

A date picker is built from `Popover` and `Calendar` (there is no `DatePicker` root component):

```text
Popover
├── PopoverTrigger
└── PopoverContent
    └── Calendar
```

## Basic

A basic date picker component.

<!-- example:date-picker-basic -->

```csharp
private DateOnly? Day { get; set; }

protected override Component? Render() =>
    Ui.Field.Class("mx-auto w-44")[Ui.FieldLabel["Date"], Ui.DatePicker.Bind(() => Day)];
```

## Range Picker

A date picker component for selecting a range of dates.

<!-- example:date-picker-range -->

```csharp
private DateRange? Days { get; set; } = new(new DateOnly(Clock.Today.Year, 1, 20), new DateOnly(Clock.Today.Year, 2, 9));

protected override Component? Render() =>
    Ui.Field.Class("mx-auto w-60")[Ui.FieldLabel["Date Picker Range"], Ui.DatePicker.Bind(() => Days)];
```

## Date of Birth

A date picker component for selecting a date of birth. This component includes a dropdown caption layout for date and month selection.

<!-- example:date-picker-dob -->

```csharp
private DateOnly? Born { get; set; }

protected override Component? Render() =>
    Ui.Field.Class("mx-auto w-44")[
        Ui.FieldLabel["Date of birth"],
        Ui.DatePicker.Bind(() => Born).Placeholder("Select date")[Ui.Calendar.Dropdown()]
    ];
```

## Input

A date picker component with an input field for selecting a date.

<!-- example:date-picker-input -->

```csharp
private DateOnly? Day { get; set; } = new(2025, 6, 1);

protected override Component? Render() =>
    Ui.Field.Class("mx-auto w-48")[Ui.FieldLabel["Subscription Date"], Ui.Input.Bind(() => Day).Placeholder("June 01, 2025")];
```

## Time Picker

A date picker component with a time input field for selecting a time.

<!-- example:date-picker-time -->

```csharp
private DateOnly? Day { get; set; }

private TimeOnly Time { get; set; } = new(10, 30);

protected override Component? Render() =>
    Ui.FieldGroup.Class("mx-auto max-w-xs flex-row")[
        Ui.Field[Ui.FieldLabel["Date"], Ui.DatePicker.Bind(() => Day).Placeholder("Select date").Class("w-32")[Ui.Calendar.Dropdown()]],
        Ui.Field.Class("w-32")[
            Ui.FieldLabel["Time"],
            Ui.Input.Bind(() => Time).Class("appearance-none bg-background [&::-webkit-calendar-picker-indicator]:hidden [&::-webkit-calendar-picker-indicator]:appearance-none")
        ]
    ];
```

## Natural Language Picker

<!-- example:date-picker-natural-language -->

```csharp
private string? Words { get; set; } = "In 2 days";

private DateOnly? Day { get; set; } = Clock.Today.AddDays(2);

private bool Open { get; set; }

protected override Component? Render() =>
    Ui.Field.Class("mx-auto max-w-xs")[
        Ui.FieldLabel["Schedule Date"],
        Ui.InputGroup[
            Ui.InputGroupInput.Bind(() => Words).Live().AfterBind(typed => Day = Read(typed) ?? Day).Placeholder("Tomorrow or next week"),
            Ui.InputGroupAddon.InlineEnd[
                Ui.Popover.Open(Open).OnOpenChange(open => Open = open)[
                    Ui.PopoverTrigger[Ui.InputGroupButton.IconXs.Aria("label", "Select date")[Lucide.Calendar]],
                    Ui.PopoverContent.Class("w-auto overflow-hidden p-0").Align(Ui.Align.End).SideOffset(8)[Ui.Calendar.Value(Day).OnChange(Picked).Dropdown()]
                ]
            ]
        ],
        Div.Class("px-1 text-sm text-muted-foreground")["Your post will be published on ", Span.Class("font-medium")[$"{Day:MMMM dd, yyyy}"], "."]
    ];

private void Picked(DateOnly? day) => (Day, Words, Open) = (day, $"{day:MMMM dd, yyyy}", false);

// "tomorrow", "next week", "in 3 weeks", or a day.
private static DateOnly? Read(string? words) => words?.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries) switch
{
    ["today"] => Clock.Today,
    ["tomorrow"] => Clock.Today.AddDays(1),
    ["next", "week"] => Clock.Today.AddDays(7),
    ["in", var count, "day" or "days"] when int.TryParse(count, out var days) => Clock.Today.AddDays(days),
    ["in", var count, "week" or "weeks"] when int.TryParse(count, out var weeks) => Clock.Today.AddDays(7 * weeks),
    _ => DateOnly.TryParse(words, out var day) ? day : null,
};
```
