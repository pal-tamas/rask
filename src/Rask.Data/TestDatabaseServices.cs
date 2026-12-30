using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data;

/// <summary>
///     The services a <see cref="TestDatabase" /> saves through, registered as an app registers them — so a save in a test
///     runs the same interceptors in the same order, and publishes its domain events to the same handlers.
/// </summary>
/// <remarks>
///     The dispatcher and every generated handler (<c>AddRaskEvents</c>), Rask.Data's interceptors (<c>AddRaskData</c>), and
///     what the batteries add to them — their fakes, and the outbox once the model has its table. Its contexts are the test
///     database's own, through <see cref="IDbContextFactory{TContext}" />, so a handler that opens one writes beside the test.
/// </remarks>
internal static class TestDatabaseServices
{
    /// <summary>The services, with what the batteries add over <paramref name="model" /> — nothing while it is not known yet.</summary>
    [RequiresUnreferencedCode(DataTrimming.EfCoreUnreferencedCode)]
    public static ServiceProvider For<[DynamicallyAccessedMembers(DataTrimming.Context)] TContext>(
        TimeProvider clock,
        IModel? model,
        Func<TContext> openWrite,
        Func<RaskReadDbContext> openRead,
        Action<IServiceCollection>? addServices,
        TestDatabaseFakes fakes,
        Core.Querying.LiveQueryTable queries)
        where TContext : RaskDbContext
    {
        var services = new ServiceCollection();
        services.AddLogging();

        // Before AddRaskData, whose TryAdd would otherwise register Rask's clock in place of the test's own.
        services.AddSingleton(clock);

        // As surely before it: whose pages a save reads again is this database's own, whatever the flow had before it.
        services.AddSingleton(queries);

        services.AddSingleton<IDbContextFactory<TContext>>(new TestContextFactory<TContext>(openWrite));
        services.AddScoped(static sp => sp.GetRequiredService<IDbContextFactory<TContext>>().CreateDbContext());
        services.AddSingleton<IDbContextFactory<RaskReadDbContext>>(new TestContextFactory<RaskReadDbContext>(openRead));

        // As the host registers them: the dispatcher first, then Data, then the batteries that follow it.
        services.AddRaskEvents();
        // A test finds the transaction that writes a second aggregate without saying why; the app may only warn.
        // It also hears what fails after a commit — a listener that ran at once, as each does with no outbox to keep it
        // for later — where an app logs it.
        services.AddRaskData(static o =>
        {
            o.OneAggregatePerTransaction = AggregatePolicy.Throw;
            o.AfterCommitFailures = AfterCommitFailure.Throw;
        });
        services.AddRaskData<TContext>();
        if (model is not null)
        {
            foreach (var battery in TestDatabaseBatteries.All)
            {
                battery.Wire<TContext>(services, model, fakes);
            }
        }

        // The test's own last, so it can stand in for any of the above; a fake only where it registered no battery itself.
        addServices?.Invoke(services);
        fakes.Settle(services);

        return services.BuildServiceProvider();
    }

    /// <summary>The interceptors <paramref name="services" /> hold, in the order the app's context is handed them.</summary>
    public static IInterceptor[] Interceptors(IServiceProvider services) => [.. services.GetServices<ISaveChangesInterceptor>()];
}
