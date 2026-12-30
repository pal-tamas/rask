namespace Rask;

/// <summary>shadcn's <c>Calendar</c>, holding the day picked in it by itself. <c>Ui.Calendar.Bind(() =&gt; r.Day)</c> writes it to a member.</summary>
public sealed partial class UiCalendar : Component
{
    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    /// <inheritdoc cref="UiBoundCalendar{T}.Dropdown" />
    public bool? Dropdown { get; set; }

    /// <inheritdoc cref="UiBoundCalendar{T}.NumberOfMonths" />
    public int? NumberOfMonths { get; set; }

    /// <inheritdoc cref="UiBoundCalendar{T}.ShowWeekNumber" />
    public bool? ShowWeekNumber { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Calendar.Value((DateOnly?)null).Class(Class).Dropdown(Dropdown).NumberOfMonths(NumberOfMonths).ShowWeekNumber(ShowWeekNumber);
}
