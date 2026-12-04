namespace Rask.Background;

/// <summary>
///     Runs the job every so often, measured from its last run: <c>[Every(Minutes = 1)]</c>, <c>[Every(Hours = 1, Minutes = 30)]</c>.
///     The parts add up; together they must be longer than zero (RASK237). <c>Rask:Jobs:&lt;JobName&gt;:Every</c> replaces it.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class EveryAttribute : ScheduleAttribute
{
    /// <summary>Days in the interval.</summary>
    public int Days { get; set; }

    /// <summary>Hours in the interval.</summary>
    public int Hours { get; set; }

    /// <summary>Minutes in the interval.</summary>
    public int Minutes { get; set; }

    /// <summary>Seconds in the interval.</summary>
    public int Seconds { get; set; }
}
