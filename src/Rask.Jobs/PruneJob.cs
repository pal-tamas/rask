using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Rask.Cqrs;
using Rask.Data;

namespace Rask.Jobs;

/// <summary>The job a <c>b.Prune(…)</c> runs as, on each tick of its schedule: the pruned entity type's name.</summary>
/// <param name="Entity">The entity type's name in the model.</param>
internal sealed record PruneJob(string Entity) : IJob
{
    /// <summary>
    ///     The name its rows carry, kept apart from any app's own job names. Still the old namespace's: rows written before
    ///     <c>Rask.Background</c> became <c>Rask.Jobs</c> carry it, and must read back.
    /// </summary>
    public const string TypeName = "Rask.Background.PruneJob";

    private static int _installed;

    /// <summary>Makes the job known: its rows read back, and it runs. Once per process.</summary>
    public static void Install()
    {
        if (Interlocked.Exchange(ref _installed, 1) == 1)
        {
            return;
        }

        JobSerializerRegistry.RegisterJob(TypeName, typeof(PruneJob));
        CqrsRegistry.RegisterRequest(typeof(PruneJob), static (services, request, ct) => ((PruneJob)request).Run(services, ct));
    }

    /// <summary>The prune the model the job runs against declares for its entity, or null when it declares none any more.</summary>
    internal PruneDeclaration? Declared()
    {
        using var context = Db.CreateContext();
        return context.Model.FindEntityType(Entity) is { } type ? BulkPrune.Of(type) as PruneDeclaration : null;
    }

    // A prune removed since this run was enqueued deletes nothing, and one turned off since the start deletes nothing either.
    // The settings are the options as they are now — rebuilt when the configuration changes — so a new Keep applies here.
    internal Task Run(IServiceProvider services, CancellationToken cancellationToken)
    {
        if (Declared() is not { } declared)
        {
            return Task.CompletedTask;
        }

        var settings = services.GetService<IOptionsMonitor<JobsOptions>>()?.CurrentValue.Prune.Find(declared.Aggregate);
        return settings is { Off: true } ? Task.CompletedTask : declared.Run(declared.KeepUnder(settings), cancellationToken);
    }
}
