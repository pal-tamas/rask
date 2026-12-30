namespace Rask;

/// <summary>A calendar's first paint, in shadcn's parts. From then on its months are the browser's (rask-calendar.ts draws the same).</summary>
internal static class CalendarDrawing
{
    internal const string DayButton = UiLook.Button + " " + UiLook.ButtonVariantGhost + " " + UiLook.ButtonSizeIcon + " " + UiLook.CalendarDayButton;

    /// <summary>The words over a list, with its arrow: shadcn's caption label of a dropdown.</summary>
    internal const string ListLabel = UiLook.CalendarCaptionLabel + " ui-calendar-list-label";

    internal const string Arrow = """<svg viewBox="0 0 24 24" width="24" height="24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m6 9 6 6 6-6"/></svg>""";

    internal static Component Months(CalendarAsk ask)
    {
        var view = ask.View;
        DateOnly[] months = [.. Enumerable.Range(0, ask.Months).Select(view.AddMonths)];
        var stop = Stop(ask, months);
        return Markup.Fragment[months.Select((month, at) => Month(ask, month, at == 0, stop))];
    }

    // The day Tab reaches: the chosen one, today, or the first that can be pressed.
    private static DateOnly Stop(CalendarAsk ask, DateOnly[] months)
    {
        var (first, last) = (months[0], months[^1].AddMonths(1).AddDays(-1));
        DateOnly[] wanted = [.. ask.Chosen.Take(1), ask.Today, .. Enumerable.Range(0, last.DayNumber - first.DayNumber + 1).Select(first.AddDays)];
        return wanted.FirstOrDefault(day => day >= first && day <= last && !ask.Refuses(day), first);
    }

    private static HTMLDivElement Month(CalendarAsk ask, DateOnly month, bool first, DateOnly stop)
    {
        var names = ask.Culture.DateTimeFormat;
        var title = month.ToString("Y", ask.Culture);
        var start = month.AddDays(-(((int)month.DayOfWeek - (int)names.FirstDayOfWeek + 7) % 7));
        var weeks = ask.FixedWeeks ? 6 : (month.DayNumber - start.DayNumber + DateTime.DaysInMonth(month.Year, month.Month) + 6) / 7;
        return (HTMLDivElement)Markup.Div.Key(month.DayNumber).Class(UiLook.CalendarMonth)[
            Markup.Div.Class(UiLook.CalendarMonthCaption)[
                ask.Lists && first ? Lists(ask, month) : Markup.Span.Class(UiLook.CalendarCaptionLabel).Role("status").Aria("live", "polite")[title]
            ],
            Markup.Table.Class(UiLook.CalendarMonthGrid).Role("grid").Aria("label", title)[
                Markup.Thead.Aria("hidden", "true")[Markup.Tr.Class(UiLook.CalendarWeekdays)[
                    ask.WeekNumbers ? Markup.Th.Key("week").Class(UiLook.CalendarWeekNumberHeader) : null,
                    Enumerable.Range(0, 7).Select(i => start.AddDays(i).DayOfWeek).Select(day =>
                        Markup.Th.Key(day).Class(UiLook.CalendarWeekday).Aria("label", names.GetDayName(day))[names.GetShortestDayName(day)])
                ]],
                Markup.Tbody[Enumerable.Range(0, weeks).Select(week => Week(ask, month, start.AddDays(week * 7), stop))]
            ]
        ];
    }

    private static Component Week(CalendarAsk ask, DateOnly month, DateOnly first, DateOnly stop) =>
        Markup.Tr.Key(first.DayNumber).Class(UiLook.CalendarWeek)[
            ask.WeekNumbers
                ? Markup.Td.Key("week").Class(UiLook.CalendarWeekNumber)[Markup.Div.Class(UiLook.CalendarDiv)[
                    ISOWeek.GetWeekOfYear(first.AddDays(((int)DayOfWeek.Thursday - (int)first.DayOfWeek + 7) % 7).ToDateTime(default)).ToString(ask.Culture)]]
                : null,
            Enumerable.Range(0, 7).Select(i => Day(ask, month, first.AddDays(i), stop))
        ];

    private static Component Day(CalendarAsk ask, DateOnly month, DateOnly day, DateOnly stop)
    {
        var ranged = string.Equals(ask.Mode, "range", StringComparison.Ordinal) && ask.Chosen.Length == 2;
        var (start, end) = (ranged && day == ask.Chosen[0], ranged && day == ask.Chosen[^1]);
        var middle = ranged && !start && !end && day > ask.Chosen[0] && day < ask.Chosen[^1];
        var chosen = start || middle || end || (!ranged && ask.Chosen.Contains(day));
        var (outside, today, off) = (day.Month != month.Month, day == ask.Today, ask.Refuses(day));
        var (own, content) = OwnOf(day, outside ? null : ask.DayButton);
        return Markup.Td.Key(day.DayNumber).Role("gridcell")
            .Class(UiLook.CalendarDay, start ? UiLook.CalendarRangeStart : null, middle ? UiLook.CalendarRangeMiddle : null, end ? UiLook.CalendarRangeEnd : null,
                today ? UiLook.CalendarToday : null, outside ? UiLook.CalendarOutside : null, off ? UiLook.CalendarDisabled : null, outside && !ask.OutsideDays ? UiLook.CalendarHidden : null)
            .Aria(Pairs.Of(("selected", chosen ? "true" : "false"), Pairs.When(off, "disabled", "true")))
            .Data(Pairs.Of(
                ("date", ChosenDays.Text(day)), Pairs.When(chosen, "selected", "true"), Pairs.When(today, "today", "true"), Pairs.When(outside, "outside", "true"), Pairs.When(off, "disabled", "true")))[
            Markup.Button.Type(ButtonType.Button).Class(DayButton, own).Disabled(off).TabIndex(day == stop && !outside ? 0 : -1).Aria("label", day.ToString("D", ask.Culture))
                .Data(Pairs.Of(
                    ("slot", "button"), ("day", ChosenDays.Text(day)), Pairs.When(chosen && !ranged, "selected-single", "true"), Pairs.When(start, "range-start", "true"),
                    Pairs.When(middle, "range-middle", "true"), Pairs.When(end, "range-end", "true")))[content]
        ];
    }

    /// <summary>What the page draws in the days of <paramref name="months" />, for the browser, which draws the months anew as they are turned.</summary>
    internal static HTMLDivElement Days(Func<DateOnly, Component?> draws, DateOnly[] months, int turn) =>
        (HTMLDivElement)Markup.Div.Hidden(true).Data(("rask-calendar-part", "days"), ("rask-calendar-days", string.Join(' ', months.Select(ChosenDays.Text).Prepend(turn.ToString(CultureInfo.InvariantCulture)))))[
            months.SelectMany(static month => Enumerable.Range(0, DateTime.DaysInMonth(month.Year, month.Month)).Select(month.AddDays)).Select(day =>
            {
                var (own, content) = OwnOf(day, draws);
                return Markup.Span.Key(day.DayNumber).Class(DayButton, own).Data("day", ChosenDays.Text(day))[content];
            })
        ];

    // The class and the content of the page's own day button; the number where it draws none.
    private static (string? Class, IEnumerable<Component?> Content) OwnOf(DateOnly day, Func<DateOnly, Component?>? draws) => draws?.Invoke(day) switch
    {
        UiCalendarDayButton button => (button.Class, button.Children ?? []),
        { } other => (null, [other]),
        null => (null, [day.Day.ToString(CultureInfo.InvariantCulture)]),
    };

    private static Component Lists(CalendarAsk ask, DateOnly month)
    {
        var names = ask.Culture.DateTimeFormat;
        return Markup.Div.Class(UiLook.CalendarDropdowns)[
            List("month", RaskStrings.Get(RaskString.DatePickerMonth, "Month"), month.Month, [.. Enumerable.Range(1, 12).Select(m => (m, names.GetAbbreviatedMonthName(m)))]),
            List("year", RaskStrings.Get(RaskString.DatePickerYear, "Year"), month.Year,
                [.. Enumerable.Range(ask.Years.First, ask.Years.Last - ask.Years.First + 1).Select(static y => (y, y.ToString(CultureInfo.InvariantCulture)))])
        ];
    }

    private static Component List(string part, string label, int chosen, (int Value, string Words)[] choices) =>
        Markup.Span.Key(part).Class(UiLook.CalendarDropdownRoot).Data("disabled", "false")[
            Markup.Select.Value(chosen.ToString(CultureInfo.InvariantCulture)).Class(UiLook.CalendarDropdown).Aria("label", label).Attributes(("data-rask-calendar-part", part), ("data-rask-unguarded", null))[
                choices.Select(static c => Markup.Option.Key(c.Value).Value(c.Value.ToString(CultureInfo.InvariantCulture))[c.Words])
            ],
            Markup.Span.Class(ListLabel).Aria("hidden", "true")[choices.FirstOrDefault(c => c.Value == chosen).Words ?? "", Markup.Raw.Value(Arrow)]
        ];
}
