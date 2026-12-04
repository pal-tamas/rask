namespace Rask.Background;

/// <summary>
///     Runs the job once a month, on a date at a wall-clock time in the app's zone: <c>[Monthly(1, "06:00")]</c>. A month too
///     short for the date runs on its last day, so <c>[Monthly(31, …)]</c> never skips February.
/// </summary>
/// <param name="day">The day of the month, 1 to 31.</param>
/// <param name="at">The time of day, <c>hh:mm</c>.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class MonthlyAttribute(int day, string at) : ScheduleAttribute
{
    /// <summary>The day of the month, 1 to 31.</summary>
    public int Day { get; } = day;

    /// <summary>The time of day, <c>hh:mm</c>.</summary>
    public string At { get; } = at;
}
