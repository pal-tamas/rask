namespace Rask.Shadcn;

/// <summary>shadcn's date picker: a button that opens a calendar. Inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</summary>
public sealed partial class UiDatePicker : Component, IFieldControl
{
    /// <summary>Shown while no day is chosen.</summary>
    public string? Placeholder { get; set; }

    /// <summary>Whether it can't be opened.</summary>
    public bool? Disabled { get; set; }

    string IFieldControl.ControlId => "";

    LambdaExpression? IFieldControl.Bound => null;

    bool IFieldControl.Locked => Disabled == true;

    Component IFieldControl.Over<T>(Expression<Func<T>> bind) => Ui.DatePicker.Bind(bind).Placeholder(Placeholder).Disabled(Disabled);
}

/// <summary>shadcn's date picker over a member: a day, or, for a moment, the calendar button with a time beside it.</summary>
/// <typeparam name="T"><c>DateOnly</c> or <c>DateTime</c>, or either with nothing chosen.</typeparam>
[RaskChainEntry("UiDatePicker")]
public sealed partial class UiBoundDatePicker<T> : UiBound<T>
{
    private bool _open;

    /// <inheritdoc cref="UiDatePicker.Placeholder" />
    public string? Placeholder { get; set; }

    private static bool HasTime => (Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T)) == typeof(DateTime);

    private static (DateOnly? Day, TimeOnly Time) Parts(object? held) => held switch
    {
        DateOnly day when day != default => (day, default),
        DateTime moment when moment != default => (DateOnly.FromDateTime(moment), TimeOnly.FromDateTime(moment)),
        _ => (null, default),
    };

    private Task Set(DateOnly? day, TimeOnly time) =>
        Commit(day is not { } chosen ? default! : (T)(HasTime ? (object)chosen.ToDateTime(time) : chosen));

    private async Task Pick(DateOnly day)
    {
        _open = false;
        await Set(day, Parts(Current()).Time).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (day, time) = Parts(Current());
        var words = day?.ToString("D", CultureInfo.CurrentCulture) ?? Placeholder ?? RaskStrings.Get(RaskString.DatePickerPlaceholder, "Pick a date");
        var trigger = Ui.Button.Outline.Id(ControlId).Class("ui-date-picker", Class).Disabled(IsLocked).Aria([.. Names().Where(static n => n.Key != "required")])
            .Aria("label", null).Data("empty", day is null ? "true" : "false")[words, Lucide.ChevronDown];
        Component picker = Ui.Popover[
            Ui.PopoverTrigger[trigger],
            Ui.PopoverContent.Align(Ui.Align.Start).Class("ui-date-picker-content").AriaLabel(words).Held(_open, shown => { _open = shown; return Task.CompletedTask; })[
                Ui.Calendar.Selected(day).OnSelect(Pick)
            ]
        ];
        return HasTime
            ? Div.Class("ui-date-time")[picker, Input.Value(time.ToString("HH:mm", CultureInfo.InvariantCulture)).Type(InputType.Time).Class(Look.Input).Data("slot", "input").Disabled(IsLocked || day is null)
                .Aria("label", RaskStrings.Get(RaskString.DatetimePickerTime, "Time")).OnChange(text => Set(day, TimeOnly.TryParse(text, CultureInfo.InvariantCulture, out var chosen) ? chosen : time))]
            : picker;
    }
}

/// <summary>shadcn's <c>Calendar</c>: a month to pick a day from. The arrows walk the days, as in a grid.</summary>
public sealed partial class UiCalendar : Component
{
    private DateOnly? _month;

    /// <summary>The day chosen.</summary>
    public DateOnly? Selected { get; set; }

    /// <summary>Runs with the day picked.</summary>
    public Callback<DateOnly> OnSelect { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var culture = CultureInfo.CurrentCulture;
        var month = _month ?? Selected ?? Clock.Today;
        month = month.AddDays(1 - month.Day);
        var back = ((int)month.DayOfWeek - (int)culture.DateTimeFormat.FirstDayOfWeek + 7) % 7;
        var first = month.AddDays(-back);
        var weeks = (back + DateTime.DaysInMonth(month.Year, month.Month) + 6) / 7;
        var stop = Selected is { } chosen && chosen.Year == month.Year && chosen.Month == month.Month ? chosen : month;
        return Div.Class(Look.Calendar, Look.CalendarRoot, Class).Data("slot", "calendar")[
            Div.Class(Look.CalendarMonths)[
                Div.Class(Look.CalendarNav)[
                    Step(-1, RaskStrings.Get(RaskString.PickerPreviousMonth, "Previous month"), Look.CalendarButtonPrevious, Lucide.ChevronLeft),
                    Step(1, RaskStrings.Get(RaskString.PickerNextMonth, "Next month"), Look.CalendarButtonNext, Lucide.ChevronRight)
                ],
                Div.Class(Look.CalendarMonth)[
                    Div.Class(Look.CalendarMonthCaption)[Span.Class(Look.CalendarCaptionLabel).Role("status")[month.ToString("Y", culture)]],
                    Table.Class(Look.CalendarMonthGrid).Role("grid").Aria("label", month.ToString("Y", culture))[
                        Thead[Tr.Class(Look.CalendarWeekdays)[Enumerable.Range(0, 7).Select(i => first.AddDays(i)).Select(d =>
                            Th.Key(d.DayOfWeek.ToString()).Class(Look.CalendarWeekday).Aria("label", d.ToString("dddd", culture))[culture.DateTimeFormat.GetShortestDayName(d.DayOfWeek)])]],
                        Tbody[Enumerable.Range(0, weeks).Select(w => Tr.Key(w.ToString(culture)).Class(Look.CalendarWeek)[Enumerable.Range(0, 7).Select(i => Day(first.AddDays(w * 7 + i), month, stop))])]
                    ]
                ]
            ]
        ];

        UiButton Step(int by, string name, string look, LucideIcon icon) =>
            Ui.Button.Ghost.Icon.Drawn("button", look).Aria("label", name).OnClick(() => { _month = month.AddMonths(by); })[icon];
    }

    private Component Day(DateOnly day, DateOnly month, DateOnly stop)
    {
        var (picked, today, outside) = (day == Selected, day == Clock.Today, day.Month != month.Month);
        return Td.Key(day.ToString("O", CultureInfo.InvariantCulture)).Class(Look.CalendarDay, today ? Look.CalendarToday : null, outside ? Look.CalendarOutside : null)
            .Role("gridcell").Aria("selected", picked ? "true" : "false").Data([.. picked ? new[] { ("selected", (string?)"true") } : [], .. today ? new[] { ("today", (string?)"true") } : [], .. outside ? new[] { ("outside", (string?)"true") } : []])[
            Ui.Button.Ghost.Icon.Drawn("button", Look.CalendarDayButton).TabIndex(day == stop ? 0 : -1).Aria("label", day.ToString("D", CultureInfo.CurrentCulture))
                .Data([("day", day.ToString("O", CultureInfo.InvariantCulture)), .. picked ? new[] { ("selected-single", (string?)"true") } : []])
                .OnClick(() => OnSelect.Invoke(day).AsTask())[day.Day.ToString(CultureInfo.CurrentCulture)]
        ];
    }
}
