using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Rask.Data;

namespace Rask.Background;

/// <summary>
///     Puts every <c>b.Prune(…)</c> of the app's model on the recurring schedule at boot — before the processor's first poll —
///     under the app's settings for it, and refuses to start over one a <c>DELETE</c> statement cannot carry out, or a
///     setting no prune answers to.
/// </summary>
/// <remarks>
///     A prune whose rows each need a rule asked in C# — <c>ValidateDelete()</c>, <c>OnDelete()</c>, a <c>LockedBy</c> — is
///     refused rather than run row by row through <c>X.Delete(id)</c>: a rule that may refuse a row makes the delete a
///     decision of the domain's, which a job of the app's own words better than a predicate over the table, and a prune that
///     loaded every row would cost what its declaration does not read as.
/// </remarks>
/// <typeparam name="TContext">The application's context.</typeparam>
internal sealed class PruneSchedules<TContext>(IDbContextFactory<TContext> contextFactory, JobsOptions options) : IHostedService
    where TContext : DbContext
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        Adopt();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Adds each declared prune that is not off to the options' recurring jobs, refusing one that cannot run.</summary>
    /// <exception cref="InvalidOperationException">
    ///     A prune's rows need a rule asked of each, a setting names no prune, or gives a <c>Keep</c> to one that reads none.
    /// </exception>
    internal void Adopt()
    {
        using var db = contextFactory.CreateDbContext();
        var declared = BulkPrune.Declaring(db.Model).Select(static type => (type, (PruneDeclaration)BulkPrune.Of(type)!)).ToList();
        RefuseUnknownSettings(declared.Select(static d => d.Item2));

        foreach (var (type, prune) in declared)
        {
            var name = type.ClrType.Name;
            if (BulkPrune.WhyNot(type) is { } why)
            {
                throw new InvalidOperationException(
                    $"{name}'s b.Prune(…) cannot run as one DELETE statement: {why}, which the statement would skip. Delete "
                    + $"those rows through {name}.Delete(id) in a job of your own, which asks it, or remove the prune.");
            }

            var settings = options.Prune.Find(prune.Aggregate);
            if (settings is { Keep: not null } && prune.Keep is null)
            {
                throw new InvalidOperationException(
                    $"Rask:Jobs:Prune:{prune.Aggregate}:Keep is set, but {name}'s b.Prune(…) reads no keep. Declare it as "
                    + $"b.Prune(({char.ToLowerInvariant(name[0])}, keep) => …, keep: 30.Days), or remove the setting.");
            }

            if (settings is not { Off: true })
            {
                options.Adopt(prune.ScheduleUnder(settings));
            }
        }
    }

    // A setting for a prune the model does not declare would do nothing, quietly — the typo that keeps rows forever.
    private void RefuseUnknownSettings(IEnumerable<PruneDeclaration> declared)
    {
        var known = declared.Select(static d => d.Aggregate).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (options.Prune.Names.FirstOrDefault(n => !known.Contains(n)) is { } unknown)
        {
            throw new InvalidOperationException(
                $"Rask:Jobs:Prune:{unknown} configures a prune, but no aggregate of {typeof(TContext).Name} named {unknown} "
                + $"declares b.Prune(…). The prunes there are: {(known.Count == 0 ? "none" : string.Join(", ", known.Order(StringComparer.Ordinal)))}.");
        }
    }
}
