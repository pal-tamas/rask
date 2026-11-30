using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Rask.Data;

namespace Rask.Background;

/// <summary>
///     Puts every <c>b.Prune(…)</c> of the app's model on the recurring schedule at boot — before the processor's first poll —
///     and refuses to start over one a <c>DELETE</c> statement cannot carry out.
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

    /// <summary>Adds each declared prune to the options' recurring jobs, refusing one that cannot run.</summary>
    /// <exception cref="InvalidOperationException">A prune has no schedule, or its rows need a rule asked of each.</exception>
    internal void Adopt()
    {
        using var db = contextFactory.CreateDbContext();
        foreach (var type in BulkPrune.Declaring(db.Model))
        {
            var declared = (PruneDeclaration)BulkPrune.Of(type)!;
            var name = type.ClrType.Name;
            if (BulkPrune.WhyNot(type) is { } why)
            {
                throw new InvalidOperationException(
                    $"{name}'s b.Prune(…) cannot run as one DELETE statement: {why}, which the statement would skip. Delete "
                    + $"those rows through {name}.Delete(id) in a job of your own, which asks it, or remove the prune.");
            }

            if (declared.Schedule.Schedule is null)
            {
                throw new InvalidOperationException(
                    $"{name}'s b.Prune(…) has no schedule. Finish it with .Daily.At(3, 0), .Every(1.Hour), "
                    + ".Weekly.On(DayOfWeek.Monday).At(9, 0) or .Monthly.On(1).At(6, 0).");
            }

            options.Adopt(declared.Schedule);
        }
    }
}
