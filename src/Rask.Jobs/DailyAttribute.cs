namespace Rask.Background;

/// <summary>
///     Runs the job once a day at a wall-clock time in the app's zone (<c>Rask:Jobs:TimeZone</c>, else the app's own), so it
///     follows daylight saving: <c>[Daily("03:00")]</c>.
/// </summary>
/// <param name="at">The time of day, <c>hh:mm</c>.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class DailyAttribute(string at) : ScheduleAttribute
{
    /// <summary>The time of day, <c>hh:mm</c>.</summary>
    public string At { get; } = at;
}
