namespace Rask;

/// <summary>shadcn's <c>Calendar</c>, holding the day picked in it by itself. <c>Ui.Calendar.Bind(() =&gt; r.Day)</c> writes it to a member.</summary>
/// <remarks>
///     <para>Written inside a <c>Ui.DatePicker</c> it is the one that opens: <c>Ui.DatePicker.Bind(() =&gt; r.Born)[Ui.Calendar.Dropdown()]</c>.</para>
///     <para><b>Range Calendar</b></para>
///     <para>Bound to a <c>DateRange</c> it picks two ends: the first press begins the range, the second ends it.</para>
///     <para><b>About</b></para>
///     <para>A day is a <c>DateOnly</c>, the same in every time zone. Today is the reader's.</para>
/// </remarks>
public sealed partial class UiCalendar : Component, IFieldControl
{
    private Func<DateOnly, Component?>? _draws;

    string IFieldControl.ControlId => "";

    LambdaExpression? IFieldControl.Bound => null;

    bool IFieldControl.Locked => false;

    Component IFieldControl.Over<T>(Expression<Func<T>> bind) => Showing(Ui.Calendar.Bind(bind));

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    /// <inheritdoc cref="UiBoundCalendar{T}.Min" />
    public DateOnly? Min { get; set; }

    /// <inheritdoc cref="UiBoundCalendar{T}.Max" />
    public DateOnly? Max { get; set; }

    /// <inheritdoc cref="UiBoundCalendar{T}.Unavailable" />
    public IReadOnlyCollection<DateOnly>? Unavailable { get; set; }

    /// <inheritdoc cref="UiBoundCalendar{T}.Month" />
    public DateOnly? Month { get; set; }

    /// <inheritdoc cref="UiBoundCalendar{T}.NumberOfMonths" />
    public int? NumberOfMonths { get; set; }

    /// <inheritdoc cref="UiBoundCalendar{T}.Dropdown" />
    public bool? Dropdown { get; set; }

    /// <inheritdoc cref="UiBoundCalendar{T}.ShowOutsideDays" />
    public bool? ShowOutsideDays { get; set; }

    /// <inheritdoc cref="UiBoundCalendar{T}.ShowWeekNumber" />
    public bool? ShowWeekNumber { get; set; }

    /// <inheritdoc cref="UiBoundCalendar{T}.FixedWeeks" />
    public bool? FixedWeeks { get; set; }

    /// <summary>What a day of the month is drawn as, where that is more than its number: <c>.DayButton(day =&gt; Ui.CalendarDayButton[$"{day.Day}", Span[PriceOf(day)]])</c>.</summary>
    /// <remarks>Of the button the calendar takes what is written in it and its <c>Class</c>. The page is asked again for the months the reader turns to.</remarks>
    /// <param name="draws">The button of a day.</param>
    public UiCalendar DayButton(Func<DateOnly, Component?>? draws)
    {
        _draws = draws;
        BuilderRuntime.MarkChanged(this);
        return this;
    }

    /// <summary><paramref name="calendar" />, with what this one says of itself.</summary>
    private UiBoundCalendar<T> Showing<T>(UiBoundCalendar<T> calendar) =>
        calendar.Class(Class).Min(Min).Max(Max).Unavailable(Unavailable).Month(Month).NumberOfMonths(NumberOfMonths).Dropdown(Dropdown)
            .ShowOutsideDays(ShowOutsideDays).ShowWeekNumber(ShowWeekNumber).FixedWeeks(FixedWeeks).DayButton(_draws);

    /// <inheritdoc />
    protected override Component? Render() => Showing(Ui.Calendar.Value((DateOnly?)null));
}
