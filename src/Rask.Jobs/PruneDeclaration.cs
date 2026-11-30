namespace Rask.Background;

/// <summary>
///     What <c>b.Prune(…)</c> declared for one aggregate: the schedule its steps worded, how long its rows are kept, and the
///     batches it deletes in. Carried on the entity type as a runtime annotation, so each model states its own; the settings
///     an app gives it (<see cref="JobsOptions.Prune" />) are laid over it at boot and at each run, never written into it.
/// </summary>
internal abstract class PruneDeclaration
{
    /// <summary>When a prune runs if its declaration names no schedule: daily at 03:00, in the app's zone.</summary>
    internal static readonly TimeOnly DefaultAt = new(3, 0);

    private protected PruneDeclaration(Type aggregate, string entity, TimeSpan? keep, int batchSize)
    {
        Aggregate = aggregate.Name;
        Keep = keep;
        BatchSize = batchSize;
        Schedule = new RecurringJob(JobName(Aggregate), () => new PruneJob(entity), []);
    }

    /// <summary>The pruned aggregate's type name: what its settings are keyed by.</summary>
    public string Aggregate { get; }

    /// <summary>How long a row is kept by default, or <see langword="null" /> for a predicate that reads no <c>keep</c>.</summary>
    public TimeSpan? Keep { get; }

    /// <summary>How many rows one statement deletes.</summary>
    public int BatchSize { get; }

    /// <summary>The recurring job, as the declaration's schedule steps worded it — no schedule when it named none.</summary>
    public RecurringJob Schedule { get; }

    /// <summary>The name of the recurring job that runs the prune of <paramref name="aggregate" />.</summary>
    internal static string JobName(string aggregate) => $"Prune:{aggregate}";

    /// <summary>How long a row is kept under <paramref name="settings" />: theirs when they say, else the declaration's.</summary>
    internal TimeSpan? KeepUnder(PruneSettings? settings) => Keep is null ? null : settings?.Keep ?? Keep;

    /// <summary>
    ///     The recurring job the app runs under <paramref name="settings" />: the declared one with a configured
    ///     <see cref="PruneSettings.Every" /> or <see cref="PruneSettings.At" /> in place of its schedule, and daily at 03:00
    ///     when neither names one.
    /// </summary>
    internal RecurringJob ScheduleUnder(PruneSettings? settings)
    {
        var job = new RecurringJob(Schedule.Name, Schedule.Factory, []) { Keep = KeepUnder(settings) };
        if (Schedule.RunsOnFirstStart)
        {
            job.RunOnFirstStart();
        }

        return settings switch
        {
            { Every: { } every } => job.Every(every),
            { At: { } at } => job.Daily.At(at),
            _ when Schedule.Schedule is { } declared => job.With(declared),
            _ => job.Daily.At(DefaultAt),
        };
    }

    /// <summary>Deletes every row matching the predicate with <paramref name="keep" /> in it, a batch at a time, until a batch comes back short.</summary>
    /// <param name="keep">How long a row is kept, for a predicate that reads it; ignored by one that does not.</param>
    /// <param name="cancellationToken">Stops between batches.</param>
    /// <returns>How many rows were deleted.</returns>
    public abstract Task<int> Run(TimeSpan? keep, CancellationToken cancellationToken);
}
