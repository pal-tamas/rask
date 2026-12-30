namespace Rask;

/// <summary>shadcn's <c>Calendar</c>, holding the day picked in it by itself. <c>Ui.Calendar.Bind(() =&gt; r.Day)</c> writes it to a member.</summary>
/// <remarks>
///     <para>Written inside a <c>Ui.DatePicker</c> it is the one that opens: <c>Ui.DatePicker.Bind(() =&gt; r.Born)[Ui.Calendar.Dropdown()]</c>.</para>
///     <para><b>Range Calendar</b></para>
///     <para>Bound to a <c>DateRange</c> it picks two ends: the first press begins the range, the second ends it.</para>
///     <para><b>About</b></para>
///     <para>A day is a <c>DateOnly</c>, the same in every time zone. Today is the reader's.</para>
/// </remarks>
public sealed partial class UiCalendar : Component
{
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

    /// <summary><paramref name="calendar" />, with what this one says of itself.</summary>
    internal UiBoundCalendar<T> Showing<T>(UiBoundCalendar<T> calendar, DateOnly? last = null) =>
        calendar.Class(Class).Min(Min).Max(Max ?? last).Unavailable(Unavailable).Month(Month).NumberOfMonths(NumberOfMonths ?? calendar.NumberOfMonths).Dropdown(Dropdown)
            .ShowOutsideDays(ShowOutsideDays).ShowWeekNumber(ShowWeekNumber).FixedWeeks(FixedWeeks);

    /// <inheritdoc />
    protected override Component? Render() => Showing(Ui.Calendar.Value((DateOnly?)null));
}
