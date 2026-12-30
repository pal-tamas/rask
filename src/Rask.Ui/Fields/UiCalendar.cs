namespace Rask;

/// <summary>shadcn's <c>Calendar</c>: a month to pick a day from.</summary>
/// <remarks>Tab walks the days of the month. The arrows, which walk them in shadcn's, come with Core's calendar in the real kit.</remarks>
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
        return Div.Class(UiLook.Calendar, UiLook.CalendarRoot, Class).Data("slot", "calendar")[
            Div.Class(UiLook.CalendarMonths)[
                Div.Class(UiLook.CalendarNav)[
                    Step(-1, RaskStrings.Get(RaskString.PickerPreviousMonth, "Previous month"), UiLook.CalendarButtonPrevious, Lucide.ChevronLeft),
                    Step(1, RaskStrings.Get(RaskString.PickerNextMonth, "Next month"), UiLook.CalendarButtonNext, Lucide.ChevronRight)
                ],
                Div.Class(UiLook.CalendarMonth)[
                    Div.Class(UiLook.CalendarMonthCaption)[Span.Class(UiLook.CalendarCaptionLabel).Role("status")[month.ToString("Y", culture)]],
                    Table.Class(UiLook.CalendarMonthGrid).Role("grid").Aria("label", month.ToString("Y", culture))[
                        Thead[Tr.Class(UiLook.CalendarWeekdays)[Enumerable.Range(0, 7).Select(i => first.AddDays(i)).Select(d =>
                            Th.Key(d.DayOfWeek.ToString()).Class(UiLook.CalendarWeekday).Aria("label", d.ToString("dddd", culture))[culture.DateTimeFormat.GetShortestDayName(d.DayOfWeek)])]],
                        Tbody[Enumerable.Range(0, weeks).Select(w => Tr.Key(w.ToString(culture)).Class(UiLook.CalendarWeek)[Enumerable.Range(0, 7).Select(i => Day(first.AddDays(w * 7 + i), month))])]
                    ]
                ]
            ]
        ];

        Component Step(int by, string name, string look, LucideIcon icon) =>
            Ui.Button.Ghost.Icon.Drawn("button", look).Aria("label", name).OnClick(() => { _month = month.AddMonths(by); })[icon];
    }

    private Component Day(DateOnly day, DateOnly month)
    {
        var (picked, today, outside) = (day == Selected, day == Clock.Today, day.Month != month.Month);
        return Td.Key(day.ToString("O", CultureInfo.InvariantCulture)).Class(UiLook.CalendarDay, today ? UiLook.CalendarToday : null, outside ? UiLook.CalendarOutside : null)
            .Role("gridcell").Aria("selected", picked ? "true" : "false").Data(Pairs.Of(Pairs.When(picked, "selected", "true"), Pairs.When(today, "today", "true"), Pairs.When(outside, "outside", "true")))[
            Ui.Button.Ghost.Icon.Drawn("button", UiLook.CalendarDayButton).TabIndex(outside ? -1 : 0).Aria("label", day.ToString("D", CultureInfo.CurrentCulture))
                .Data(Pairs.Of(("day", day.ToString("O", CultureInfo.InvariantCulture)), Pairs.When(picked, "selected-single", "true")))
                .OnClick(() => OnSelect.Invoke(day).AsTask())[day.Day.ToString(CultureInfo.CurrentCulture)]
        ];
    }
}
