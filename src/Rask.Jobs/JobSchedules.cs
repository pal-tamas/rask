using System.ComponentModel;

namespace Rask.Jobs;

/// <summary>
///     Machinery: the jobs a <see cref="ScheduleAttribute" /> put on a schedule, as the build found them. Each assembly's
///     generated initializer hands in its own set; the processor runs them beside every <c>b.Prune(…)</c>, under the app's
///     <c>Rask:Jobs:&lt;JobName&gt;</c> settings.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class JobSchedules
{
    private static readonly Lock _lock = new();
    private static readonly List<(object Key, RecurringJob[] Jobs)> _groups = [];
    private static volatile RecurringJob[] _declared = [];

    /// <summary>Every scheduled job found so far, in the order the assemblies handed them in.</summary>
    internal static IReadOnlyList<RecurringJob> Declared => _declared;

    /// <summary>
    ///     Installs <paramref name="jobs" /> as the complete set <paramref name="group" /> declares, replacing what it declared
    ///     before — so a hot reload that renames or drops a scheduled job drops its old schedule too.
    /// </summary>
    /// <param name="group">The generated class of the assembly that declares them, compared by reference.</param>
    /// <param name="jobs">Its scheduled jobs.</param>
    public static void Replace(object group, params RecurringJob[] jobs)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(jobs);
        lock (_lock)
        {
            var at = _groups.FindIndex(g => ReferenceEquals(g.Key, group));
            if (at < 0)
            {
                _groups.Add((group, jobs));
            }
            else
            {
                _groups[at] = (group, jobs);
            }

            _declared = [.. _groups.SelectMany(static g => g.Jobs)];
        }
    }

    /// <summary>A job of <typeparamref name="TJob" /> every <paramref name="interval" />: <c>[Every(…)]</c>.</summary>
    public static RecurringJob Every<TJob>(TimeSpan interval, bool runOnFirstStart = false)
        where TJob : IJob, new() => Declare<TJob>(runOnFirstStart).Every(interval);

    /// <summary>A job of <typeparamref name="TJob" /> daily at <paramref name="hour" />:<paramref name="minute" />: <c>[Daily("03:00")]</c>.</summary>
    public static RecurringJob Daily<TJob>(int hour, int minute, bool runOnFirstStart = false)
        where TJob : IJob, new() => Declare<TJob>(runOnFirstStart).Daily.At(hour, minute);

    /// <summary>A job of <typeparamref name="TJob" /> weekly on <paramref name="day" />: <c>[Weekly(DayOfWeek.Monday, "09:00")]</c>.</summary>
    public static RecurringJob Weekly<TJob>(DayOfWeek day, int hour, int minute, bool runOnFirstStart = false)
        where TJob : IJob, new() => Declare<TJob>(runOnFirstStart).Weekly.On(day).At(hour, minute);

    /// <summary>A job of <typeparamref name="TJob" /> monthly on day <paramref name="day" />: <c>[Monthly(1, "06:00")]</c>.</summary>
    public static RecurringJob Monthly<TJob>(int day, int hour, int minute, bool runOnFirstStart = false)
        where TJob : IJob, new() => Declare<TJob>(runOnFirstStart).Monthly.On(day).At(hour, minute);

    private static RecurringJob Declare<TJob>(bool runOnFirstStart)
        where TJob : IJob, new()
    {
        var job = new RecurringJob(typeof(TJob).Name, static () => new TJob(), []);
        return runOnFirstStart ? job.RunOnFirstStart() : job;
    }

    /// <summary>
    ///     The job <paramref name="declared" /> runs as under <paramref name="settings" />: its own schedule, or the configured
    ///     <c>Every</c> or <c>At</c> (daily) in its place; <see langword="null" /> when the settings turn it <c>Off</c>.
    /// </summary>
    internal static RecurringJob? Under(RecurringJob declared, JobScheduleSettings? settings)
    {
        if (settings is { Off: true })
        {
            return null;
        }

        var job = new RecurringJob(declared.Name, declared.Factory, []);
        if (declared.RunsOnFirstStart)
        {
            job.RunOnFirstStart();
        }

        return settings switch
        {
            // A non-positive Every is the validator's to refuse, naming its key: here it leaves the declared schedule.
            { Every: { } every } when every > TimeSpan.Zero => job.Every(every),
            { At: { } at } => job.Daily.At(at),
            _ => job.With(declared.Schedule!),
        };
    }
}
