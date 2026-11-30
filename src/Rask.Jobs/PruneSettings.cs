namespace Rask.Background;

/// <summary>
///     What configuration says of one prune, over what its <c>b.Prune(…)</c> declared: how long its rows are kept, when it
///     runs, or that it does not run at all. Every value left unset keeps the declaration's.
/// </summary>
/// <remarks>
///     <code>
///     c.Jobs.Configure(o =&gt; o.Prune["QueuedMail"].Keep = 60.Days);
///     </code>
///     The same in configuration, by the pruned aggregate's name: <c>Rask:Jobs:Prune:QueuedMail:Keep</c> is
///     <c>60.00:00:00</c>, <c>…:At</c> is <c>04:00</c>, <c>…:Every</c> is <c>00:30:00</c>, <c>…:Off</c> is <c>true</c>.
/// </remarks>
public sealed class PruneSettings
{
    /// <summary>
    ///     How long a row is kept: the <c>keep</c> the predicate reads, in place of the declaration's. Read at each run, so a
    ///     changed value applies on the next one. Only a prune declared with a <c>keep</c> has one.
    /// </summary>
    public TimeSpan? Keep { get; set; }

    /// <summary>Runs it once a day at this time, in <see cref="JobsOptions.TimeZone" />, in place of the declared schedule.</summary>
    public TimeOnly? At { get; set; }

    /// <summary>Runs it every this long, in place of the declared schedule.</summary>
    public TimeSpan? Every { get; set; }

    /// <summary>Leaves it off the schedule: its rows are kept until it is on again.</summary>
    public bool Off { get; set; }
}
