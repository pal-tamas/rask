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
