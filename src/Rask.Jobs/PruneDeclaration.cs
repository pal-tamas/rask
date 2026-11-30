namespace Rask.Background;

/// <summary>
///     What <c>b.Prune(…)</c> declared for one aggregate: the recurring job that runs it and the batches it deletes in. Carried
///     on the entity type as a runtime annotation, so each model states its own.
/// </summary>
internal abstract class PruneDeclaration
{
    private protected PruneDeclaration(Type aggregate, string entity, int batchSize)
    {
        BatchSize = batchSize;
        Schedule = new RecurringJob($"Prune:{aggregate.Name}", () => new PruneJob(entity), []);
    }

    /// <summary>How many rows one statement deletes.</summary>
    public int BatchSize { get; }

    /// <summary>The recurring job, as the declaration's schedule steps worded it.</summary>
    public RecurringJob Schedule { get; }

    /// <summary>Deletes every matching row, a batch at a time, until a batch comes back short.</summary>
    /// <returns>How many rows were deleted.</returns>
    public abstract Task<int> Run(CancellationToken cancellationToken);
}
