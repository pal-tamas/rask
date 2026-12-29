namespace Rask.Jobs;

/// <summary>
///     A job that runs by the clock: every night, every Monday, every ten minutes. Written in <c>Program.cs</c>, and run once however many
///     instances of the app there are.
/// </summary>
/// <remarks>
///     <para>
///         The time is the app's own, <c>Clock.Zone</c>, summer time included. A new schedule waits for its next time. A run missed while the app was down is made up for once, when
///         it starts. Two schedules of one job each take a name: <c>.Named("evening")</c>.
///     </para>
///     <para>
///         Nobody enqueued such a job, so nobody is signed in and no tenant is set. <c>[EachTenant]</c> on its handler runs it once in
///         every tenant, each a job of its own: one tenant's failure stops no other.
///     </para>
///     <para><b>Rows that may go</b></para>
///     <para>
///         <c>b.Prune(…)</c> in an aggregate's <c>Configure</c> is a schedule too: every night at 03:00 unless you say when. Rask keeps
///         its own tables short in the same way.
///     </para>
///     <list type="table">
///         <listheader><term>Rows of</term><description>Go</description></listheader>
///         <item><term><c>Job</c>, <c>OutboxMessage</c></term><description>7 days after they are done; one that failed for good stays</description></item>
///         <item><term><c>QueuedMail</c></term><description>30 days after it was sent; one that failed for good stays</description></item>
///         <item><term><c>Session</c></term><description>a day after it ended</description></item>
///         <item><term><c>CacheEntry</c>, <c>PushSubscriber</c></term><description>when they expire</description></item>
///     </list>
///     <para>
///         The app's settings change each by its name: <c>Rask:Jobs:Prune:QueuedMail:Keep</c>, <c>:At</c>, <c>:Every</c>, or <c>:Off</c>.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Work for a thousand customers in one scheduled job: it fails for one and begins again for all. Let the schedule enqueue one job
///         for each.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed record CloseDay : IJob;
///
/// [EachTenant]
/// public sealed class CloseDayHandler : IJobHandler<CloseDay>
/// {
///     public async Task Handle(CloseDay job) => await Mail.To("office@example.com").Send(new DayClosed());
/// }
///
/// public sealed partial class DayClosed : Mail
/// {
///     protected override string Subject => "The day is closed";
///
///     protected override Component Body() => P["Yesterday's figures are final."];
/// }
///
/// public static class Program
/// {
///     public static void Main(string[] args) =>
///         RaskApp.Create(args)
///             .Configure(c =>
///             {
///                 c.Jobs.Run<CloseDay>().Daily.At(1, 30);
///                 c.Jobs.Run<CloseDay>().Weekly.On(DayOfWeek.Monday).At(9, 0).Named("monday");
///             })
///             .Run<App>();
/// }
///
/// public sealed partial class App : Component
/// {
///     protected override Component? Render() => Main[Outlet];
/// }
///     ]]></code>
/// </example>
/// <page address="schedules" title="Schedules" group="Backend services" order="3" steps="none" members="RecurringJob" search="Recurring jobs in .NET: daily, weekly, every hour" />
public sealed class RecurringJob
{
    private readonly List<RecurringJob> _siblings;

    internal RecurringJob(string name, Func<IJob> factory, List<RecurringJob> siblings)
    {
        Name = name;
        Factory = factory;
        _siblings = siblings;
    }

    /// <summary>The durable name this job's last run is recorded under.</summary>
    public string Name { get; private set; }

    /// <summary>When it is due. Null until a cadence step is taken, which the host refuses to start without.</summary>
    public Schedule? Schedule { get; private set; }

    /// <summary>
    ///     For the job a <c>b.Prune(…)</c> runs as: how long its rows are kept, as the app was configured when it started
    ///     (<see cref="PruneSettings.Keep" /> over the declaration's <c>keep</c>). <see langword="null" /> for every other job,
    ///     and for a prune whose predicate reads no <c>keep</c>.
    /// </summary>
    public TimeSpan? Keep { get; internal init; }

    /// <summary>Builds the job to enqueue on each tick. Call it to run one off-schedule.</summary>
    public Func<IJob> Factory { get; }

    /// <summary>Runs it every <paramref name="interval"/>, measured from its last run.</summary>
    public RecurringJob Every(TimeSpan interval)
    {
        if (interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(interval), interval, "A recurring interval must be positive.");
        }

        return With(new EverySchedule(interval));
    }

    /// <summary>Runs it once a day, at the time the next step gives.</summary>
    public DailyJob Daily => new(this);

    /// <summary>Runs it once a week, on the day the next step gives.</summary>
    public WeeklyJob Weekly => new(this);

    /// <summary>Runs it once a month, on the date the next step gives.</summary>
    public MonthlyJob Monthly => new(this);

    /// <summary>Whether its very first start catches up on the occurrence just past, instead of waiting for the next one.</summary>
    public bool RunsOnFirstStart { get; private set; }

    /// <summary>
    /// Runs it once as soon as it is first scheduled — on the first start of an app that never ran it, or after its name
    /// changed — for the occurrence that has just gone by. Without it, a new schedule waits for its next occurrence: a
    /// nightly backup deployed at noon runs that night, not at noon.
    /// </summary>
    public RecurringJob RunOnFirstStart()
    {
        RunsOnFirstStart = true;
        return this;
    }

    /// <summary>Records its runs under <paramref name="name"/> instead of the job's type name.</summary>
    public RecurringJob Named(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        RefuseADuplicateName(name);
        Name = name;
        return this;
    }

    /// <summary>
    /// Refuses a name another schedule already answers to. Two schedules sharing a name share one
    /// <see cref="RecurringJobState"/> row, so each would keep marking the other as having just run, and
    /// between them they would fire once — the failure that looks like "the second one never runs".
    /// </summary>
    internal void RefuseADuplicateName(string name)
    {
        if (_siblings.Any(r => !ReferenceEquals(r, this) && string.Equals(r.Name, name, StringComparison.Ordinal)))
        {
            throw new ArgumentException(
                $"'{name}' is already scheduled. Two schedules for one job need distinct names: "
                + $"give one of them .Named(\"{name.ToLowerInvariant()}-nightly\").",
                nameof(name));
        }
    }

    internal RecurringJob With(Schedule schedule)
    {
        Schedule = schedule;
        return this;
    }
}
