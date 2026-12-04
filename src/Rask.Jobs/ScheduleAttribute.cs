namespace Rask.Background;

/// <summary>
///     Puts a job on a schedule where the job is declared: <c>[Every(Minutes = 1)]</c>, <c>[Daily("03:00")]</c>,
///     <c>[Weekly(DayOfWeek.Monday, "09:00")]</c>, <c>[Monthly(1, "06:00")]</c>. The build finds it — nothing is registered —
///     and a fresh job is made for each run, so a scheduled job takes no arguments (RASK236).
/// </summary>
/// <remarks>
///     Its runs are recorded under the job's type name, which is also the key that configures it:
///     <c>Rask:Jobs:&lt;JobName&gt;:Every</c> (<c>00:05:00</c>), <c>…:At</c> (<c>04:00</c>, daily) and <c>…:Off</c>
///     (<c>true</c>) replace what the attribute says, read at start. A key that names no scheduled job fails the start.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public abstract class ScheduleAttribute : Attribute
{
    private protected ScheduleAttribute()
    {
    }

    /// <summary>
    ///     Runs it once as soon as it is first scheduled — on the first start of an app that never ran it, or after its type
    ///     was renamed — for the occurrence that has just gone by. Without it a new schedule waits for its next occurrence: a
    ///     nightly backup deployed at noon runs that night, not at noon.
    /// </summary>
    public bool RunOnFirstStart { get; set; }
}
