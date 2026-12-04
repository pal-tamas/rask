namespace Rask.Background;

/// <summary>Runs the job once a week, on a day at a wall-clock time in the app's zone: <c>[Weekly(DayOfWeek.Monday, "09:00")]</c>.</summary>
/// <param name="day">The weekday it runs on.</param>
/// <param name="at">The time of day, <c>hh:mm</c>.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class WeeklyAttribute(DayOfWeek day, string at) : ScheduleAttribute
{
    /// <summary>The weekday it runs on.</summary>
    public DayOfWeek Day { get; } = day;

    /// <summary>The time of day, <c>hh:mm</c>.</summary>
    public string At { get; } = at;
}
