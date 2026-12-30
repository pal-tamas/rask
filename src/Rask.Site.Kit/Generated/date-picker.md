# Date Picker

A date picker component with range and presets.

<!-- example:date-picker-demo -->

```csharp
private DateOnly? ChosenDate { get; set; }

protected override Component? Render() =>
    Ui.Popover[
        Ui.PopoverTrigger[
            Ui.Button.Outline.Class("w-[212px] justify-between text-left font-normal data-[empty=true]:text-muted-foreground").Data("empty", (ChosenDate is null) ? "true" : "false")[
                ChosenDate is not null ? $"{ChosenDate:MMMM d, yyyy}" : (Component)Span["Pick a date"],
                Lucide.ChevronDown
            ]
        ],
        Ui.PopoverContent.Class("w-auto p-0").Align(Ui.Align.Start)[Ui.Calendar.Bind(() => ChosenDate)]
    ];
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
private DateOnly? ChosenDate { get; set; }

protected override Component? Render() =>
    Ui.Field.Class("mx-auto w-44")[
        Ui.FieldLabel.For("date-picker-simple")["Date"],
        Ui.Popover[
            Ui.PopoverTrigger[
                Ui.Button.Outline.Id("date-picker-simple").Class("justify-start font-normal")[
                    ChosenDate is not null ? $"{ChosenDate:MMMM d, yyyy}" : (Component)Span["Pick a date"]
                ]
            ],
            Ui.PopoverContent.Class("w-auto p-0").Align(Ui.Align.Start)[Ui.Calendar.Bind(() => ChosenDate)]
        ]
    ];
```

## Range Picker

A date picker component for selecting a range of dates.

<!-- example:date-picker-range -->

```csharp
private DateRange? ChosenDate { get; set; } = DateRange.Create(new DateOnly(Clock.Today.Year, 1, 20), new DateOnly(Clock.Today.Year, 1, 20).AddDays(20));

protected override Component? Render() =>
    Ui.Field.Class("mx-auto w-60")[
        Ui.FieldLabel.For("date-picker-range")["Date Picker Range"],
        Ui.Popover[
            Ui.PopoverTrigger[
                Ui.Button.Outline.Id("date-picker-range").Class("justify-start px-2.5 font-normal")[
                    Lucide.Calendar,
                    ChosenDate is not null ? $"{ChosenDate.From:MMM dd, yyyy} - {ChosenDate.To:MMM dd, yyyy}" : (Component)Span["Pick a date"]
                ]
            ],
            Ui.PopoverContent.Class("w-auto p-0").Align(Ui.Align.Start)[Ui.Calendar.Bind(() => ChosenDate).NumberOfMonths(2)]
        ]
    ];
```

## Date of Birth

A date picker component for selecting a date of birth. This component includes a dropdown caption layout for date and month selection.

<!-- example:date-picker-dob -->

```csharp
private bool Open { get; set; }
private DateOnly? ChosenDate { get; set; }

protected override Component? Render() =>
    Ui.Field.Class("mx-auto w-44")[
        Ui.FieldLabel.For("date")["Date of birth"],
        Ui.Popover.Open(Open).OnOpenChange(open => { Open = open; })[
            Ui.PopoverTrigger[
                Ui.Button.Outline.Id("date").Class("justify-start font-normal")[
                    (ChosenDate is not null ? $"{ChosenDate:d}" : "Select date")
                ]
            ],
            Ui.PopoverContent.Class("w-auto overflow-hidden p-0").Align(Ui.Align.Start)[
                Ui.Calendar.Bind(() => ChosenDate).AfterBind(_ => { Open = false; }).Dropdown()
            ]
        ]
    ];
```

## Input

A date picker component with an input field for selecting a date.

<!-- example:date-picker-input -->

```csharp
private DateOnly? Day { get; set; } = new(2025, 6, 1);

private string? Typed { get; set; } = "June 01, 2025";

private bool Open { get; set; }

protected override Component? Render() =>
    Ui.Field.Class("mx-auto w-48")[
        Ui.FieldLabel.For("date-required")["Subscription Date"],
        Ui.InputGroup[
            Ui.InputGroupInput.Bind(() => Typed).Live().AfterBind(typed => Day = DateOnly.TryParse(typed, CultureInfo.CurrentCulture, out var day) ? day : Day).Id("date-required").Placeholder("June 01, 2025"),
            Ui.InputGroupAddon.InlineEnd[
                Ui.Popover.Open(Open).OnOpenChange(open => Open = open)[
                    Ui.PopoverTrigger[Ui.InputGroupButton.IconXs.Id("date-picker").Aria("label", "Select date")[Lucide.Calendar]],
                    Ui.PopoverContent.Class("w-auto overflow-hidden p-0").Align(Ui.Align.End).AlignOffset(-8).SideOffset(10)[Ui.Calendar.Value(Day).OnChange(Picked)]
                ]
            ]
        ]
    ];

private void Picked(DateOnly? day) => (Day, Typed, Open) = (day, $"{day:MMMM dd, yyyy}", false);
```

## Time Picker

A date picker component with a time input field for selecting a time.

<!-- example:date-picker-time -->

```csharp
private bool Open { get; set; }
private DateOnly? ChosenDate { get; set; }

protected override Component? Render() =>
    Ui.FieldGroup.Class("mx-auto max-w-xs flex-row")[
        Ui.Field[
            Ui.FieldLabel.For("date-picker-optional")["Date"],
            Ui.Popover.Open(Open).OnOpenChange(open => { Open = open; })[
                Ui.PopoverTrigger[
                    Ui.Button.Outline.Id("date-picker-optional").Class("w-32 justify-between font-normal")[
                        (ChosenDate is not null ? $"{ChosenDate:MMMM d, yyyy}" : "Select date"),
                        Lucide.ChevronDown
                    ]
                ],
                Ui.PopoverContent.Class("w-auto overflow-hidden p-0").Align(Ui.Align.Start)[
                    Ui.Calendar.Bind(() => ChosenDate).AfterBind(_ => { Open = false; }).Dropdown()
                ]
            ]
        ],
        Ui.Field.Class("w-32")[
            Ui.FieldLabel.For("time-picker-optional")["Time"],
            Ui.Input.Value("10:30:00").Type(InputType.Time).Id("time-picker-optional").Class("appearance-none bg-background [&::-webkit-calendar-picker-indicator]:hidden [&::-webkit-calendar-picker-indicator]:appearance-none")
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
    ["in", var count, "day" or "days"] when int.TryParse(count, CultureInfo.CurrentCulture, out var days) => Clock.Today.AddDays(days),
    ["in", var count, "week" or "weeks"] when int.TryParse(count, CultureInfo.CurrentCulture, out var weeks) => Clock.Today.AddDays(7 * weeks),
    _ => DateOnly.TryParse(words, CultureInfo.CurrentCulture, out var day) ? day : null,
};
```
