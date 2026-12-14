using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Jobs;

namespace Rask.Tests.Shared;

/// <summary>
///     A battery's own <c>b.Prune(…)</c>, driven as the app drives it: put on the schedule by the boot that does it, then one
///     run of its recurring job handed to the job registry as the processor hands it — so a test reads the schedule an operator
///     sees and the rows a run deletes.
/// </summary>
internal static class BatteryPrune
{
    /// <summary>Starts the boot step that schedules the prunes of <paramref name="app" />'s model.</summary>
    internal static async Task Schedule(IServiceProvider app, CancellationToken cancellationToken)
    {
        foreach (var service in app.GetServices<IHostedService>().Where(static s => s.GetType().Name.StartsWith("PruneSchedules", StringComparison.Ordinal)))
        {
            await service.StartAsync(cancellationToken);
        }
    }

    /// <summary>The recurring job that prunes <paramref name="aggregate" />, as scheduled.</summary>
    internal static RecurringJob Of(IServiceProvider app, string aggregate) =>
        app.GetRequiredService<JobsOptions>().RecurringJobs.Single(r => r.Name == $"Prune:{aggregate}");

    /// <summary>Schedules the prunes, then runs the one of <paramref name="aggregate" /> once.</summary>
    internal static async Task Run(IServiceProvider app, string aggregate, CancellationToken cancellationToken)
    {
        if (!app.GetRequiredService<JobsOptions>().RecurringJobs.Any(r => r.Name == $"Prune:{aggregate}"))
        {
            await Schedule(app, cancellationToken);
        }

        await using var scope = app.CreateAsyncScope();

        // The work in progress, as the processor makes each job's scope: the model's writes reach the app through it.
        using var work = Data.Db.UseScope(scope.ServiceProvider);
        await RunJob(Of(app, aggregate).Factory(), scope.ServiceProvider, cancellationToken);
    }

    // JobRegistry.Run is Rask.Jobs' own, as the processor calls it; the batteries' test projects reach it by reflection rather
    // than each being made a friend of Rask.Jobs.
    private static Task RunJob(IJob job, IServiceProvider services, CancellationToken cancellationToken) =>
        (Task)typeof(JobRegistry)
            .GetMethod("Run", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [job, services, cancellationToken])!;
}
