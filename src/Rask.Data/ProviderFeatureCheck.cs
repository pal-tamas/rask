using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Rask.Data;

/// <summary>
/// Model metadata the context's provider would silently ignore — a
/// exclusive range (<c>IExclusive&lt;…&gt;</c>) or a
/// <see cref="FullTextSearchBuilderExtensions.HasFullTextSearch{TEntity}"/> index — or that nothing in the app would act
/// on — a <c>b.Prune(…)</c> with no job processor to run it — reported at boot.
/// </summary>
/// <remarks>
/// <para>
/// Both are model metadata a provider has to turn into DDL. <c>UseRaskSqlite</c> does, and a plain
/// <c>UseSqlite</c>, <c>UseNpgsql</c> or <c>UseSqlServer</c> does not — so on those the app builds, migrates
/// and passes every test that does not deliberately exercise the feature, and then accepts the double booking
/// the rule was declared to stop, or fails on the first search. That is the failure this refuses to let ship.
/// </para>
/// <para>
/// THE MODEL AND THE SERVICES, NOT THE DATABASE: both are available without a connection, so this runs on an
/// app that has not migrated yet, and it fails only on a code mistake.
/// </para>
/// </remarks>
/// <typeparam name="TContext">The context <c>AddRaskData&lt;TContext&gt;</c> bound.</typeparam>
internal sealed class ProviderFeatureCheck<[DynamicallyAccessedMembers(DataTrimming.Context)] TContext>(IServiceProvider services) : IHostedService
    where TContext : DbContext
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        // Resolved rather than injected: AddRaskData<TContext> has never required the factory up front — the
        // ambient binding resolves it lazily — so an app that registered its context with AddDbContext must
        // not start failing at boot with a DI error about a factory it never asked for. A scoped context is
        // just as good a place to read the model from, and with neither there is nothing to check.
        using var scope = services.CreateScope();
        using var owned = scope.ServiceProvider.GetService<IDbContextFactory<TContext>>()?.CreateDbContext();
        var db = owned ?? scope.ServiceProvider.GetService<TContext>();
        if (db is null)
        {
            return Task.CompletedTask;
        }

        // Resolved without GetService<T>, which throws when the provider registers no migrations generator at
        // all (the in-memory provider) — that provider enforces nothing either, and deserves the same message.
        var generator = db.GetInfrastructure().GetService(typeof(IMigrationsSqlGenerator));
        var provider = db.Database.ProviderName ?? "this provider";

        if (!HoldsNoOverlap(db, generator) && Declaring(db.Model, NoOverlapRule.Annotation) is { Count: > 0 } ranges)
        {
            throw new InvalidOperationException(
                $"{Subject(ranges)} an exclusive range, but {provider} does not enforce it, so overlapping rows "
                + $"would be accepted without an error. Configure {typeof(TContext).Name} with UseRaskSqlite, "
                + "UseRaskSqlServer or UseRaskPostgres, whose migrations write the rule, or drop IExclusive.");
        }

        if (generator is not IFullTextSearchEnforcer && Declaring(db.Model, FullTextSearchSpec.AnnotationName) is { Count: > 0 } searches)
        {
            throw new InvalidOperationException(
                $"{Subject(searches)} HasFullTextSearch, but {provider} does not support it, so every Search(text) "
                + "would fail. Full-text search runs on SQLite and PostgreSQL: configure "
                + $"{typeof(TContext).Name} with UseRaskSqlite(services) from Rask.SQLite.EntityFrameworkCore (on a plain "
                + "UseSqlite, such as a browser app's, add .UseRaskFullTextSearch()) or UseRaskPostgres(services) from "
                + "Rask.Postgres — or remove the declaration.");
        }

        if (generator is not IJsonIndexEnforcer && Declaring(db.Model, JsonIndexSpec.AnnotationName) is { Count: > 0 } paths)
        {
            // Refused rather than ignored: without the index every filter on the path still works, and quietly
            // reads every row, which is the one outcome the declaration exists to rule out.
            throw new InvalidOperationException(
                $"{Subject(paths)} HasJsonIndex, but {provider} does not create it, so every filter on the path would "
                + "read the whole table. JSON indexes are SQLite-only for now: configure "
                + $"{typeof(TContext).Name} with UseRaskSqlite(services) from Rask.SQLite.EntityFrameworkCore, or "
                + "remove the declaration.");
        }

        RefuseAnUnrunPrune(db, scope.ServiceProvider);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    // A prune is a recurring job: without Rask.Jobs' processor in the app, the rows it was declared to clear pile up.
    // A battery's own retention (Rask's IInfrastructure tables) is left out: a hand-wired host that maps a battery's
    // tables without the job queue keeps those rows, as it chose, and nothing of the app's is lost.
    private static void RefuseAnUnrunPrune(DbContext db, IServiceProvider scope)
    {
        if (scope.GetService<PruneRunner>() is null &&
            BulkPrune.Declaring(db.Model)
                .Where(static e => !typeof(IInfrastructure).IsAssignableFrom(e.ClrType))
                .Select(static e => e.DisplayName()).Order(StringComparer.Ordinal).ToList() is { Count: > 0 } pruned)
        {
            throw new InvalidOperationException(
                $"{Subject(pruned)} b.Prune(…), but nothing in this app runs it: a prune is a recurring job. Register the job "
                + $"queue with services.AddRaskJobs<{typeof(TContext).Name}>() (a RaskApp always has it), "
                + "or remove the declaration.");
        }
    }

    // SQLite's migrations generator writes the triggers itself; PostgreSQL's and SQL Server's rules are statements Rask's
    // migrations differ adds — so through UseRaskPostgres or UseRaskSqlServer, not a plain UseNpgsql or UseSqlServer.
    private static bool HoldsNoOverlap(DbContext db, object? generator) =>
        generator is INoOverlapEnforcer ||
        (db.Database.ProviderName is ProviderNames.Postgres or ProviderNames.SqlServer &&
         db.GetInfrastructure().GetService(typeof(IMigrationsModelDiffer)) is RaskMigrationsModelDiffer);

    private static List<string> Declaring(IModel model, string annotation) =>
        model.GetEntityTypes()
            .Where(e => e.FindAnnotation(annotation) is not null)
            .Select(static e => e.DisplayName())
            .Order(StringComparer.Ordinal)
            .ToList();

    private static string Subject(List<string> declaring) =>
        declaring.Count == 1
            ? $"{declaring[0]} declares"
            : $"{string.Join(", ", declaring)} declare";
}
