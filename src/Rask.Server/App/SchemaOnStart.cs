using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rask.Data;
using Rask.Server;

namespace Rask;

/// <summary>
/// The app's database at start: checked against its migrations — or, where migrating on start is on, brought up to them —
/// before anything that needs the tables runs. Also what <c>dotnet App.dll rask db migrate|pending</c> runs.
/// </summary>
/// <remarks>
/// <para>
/// Outside Development an app does not migrate as it starts: <c>rask deploy</c> runs <c>rask db migrate</c> as a step of
/// its own, with the new image, while the version before it still serves — and only then starts the new one. The start
/// only checks: a database behind the migrations (or their data steps) stops it, naming what is pending, so the deploy
/// keeps the version that serves. In Development the start applies them itself, so a clone runs with <c>dotnet run</c>
/// alone. <c>Rask:Database:MigrateOnStart</c> says otherwise either way, and a <c>RaskApp</c>'s
/// <c>c.MigrateOnStart</c> wins over that.
/// </para>
/// <para>
/// In <see cref="StartingAsync"/>, which the host runs for every lifecycle service before it calls ANY hosted
/// service's <c>StartAsync</c> — so it is ahead of the jobs, outbox and mail workers and of the web server itself,
/// whatever order they were registered in. Until it is done nothing is listening, so <c>/health</c> cannot answer
/// Healthy over a database behind the code. At start rather than at <c>Build</c>, so a test that builds the app and
/// never starts it touches no database.
/// </para>
/// <para>
/// Two instances migrating together are EF Core's to settle: <c>Migrate</c> takes its migration lock on every provider.
/// A hand-wired host gets this service from <c>AddRaskData&lt;TContext&gt;(…).OwnsSchema()</c>.
/// </para>
/// </remarks>
internal sealed class SchemaOnStart<TContext>(
    IDbContextFactory<TContext> contexts,
    ILoggerFactory loggers,
    IConfiguration configuration,
    IHostEnvironment environment,
    MigrateOnStartChoice? choice = null)
    : IHostedLifecycleService, IAppMigration
    where TContext : DbContext
{
    private readonly ILogger _log = loggers.CreateLogger("Rask.Migrations");

    /// <summary>Whether the start applies the migrations rather than only checking them: code, else the setting, else Development.</summary>
    private bool Migrates =>
        choice?.Migrate ?? configuration.GetValue<bool?>(RaskDatabase.MigrateOnStartKey) ?? environment.IsDevelopment();

    public Task StartingAsync(CancellationToken cancellationToken) =>
        Migrates ? MigrateAsync(cancellationToken) : VerifyAsync(cancellationToken);

    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            if (!HasMigrations(db))
            {
                return;
            }

            // A migration that moves the data — every row's moment, say — takes minutes, not a command's thirty seconds.
            // Nothing here bounds it: `rask deploy` holds the whole step to its own "migrate" deadline.
            db.Database.SetCommandTimeout(TimeSpan.Zero);

            var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).ToList();
            if (pending.Count > 0)
            {
                var names = string.Join(", ", pending);
                MigrateOnStartLog.Applying(_log, pending.Count, names);

                await ApplyAsync(db, names, cancellationToken).ConfigureAwait(false);
            }

            // With nothing pending too: a migration `dotnet ef` applied ran none of its C#.
            await RunDataStepsAsync(db, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Stops the start when the database is behind the migrations, naming what is pending; reads, never writes.
    /// </summary>
    private async Task VerifyAsync(CancellationToken cancellationToken)
    {
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            if (!HasMigrations(db))
            {
                return;
            }

            var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).ToList();
            var steps = pending.Count == 0 ? await DataSteps.PendingAsync(db, cancellationToken).ConfigureAwait(false) : [];
            if (pending.Count == 0 && steps.Count == 0)
            {
                return;
            }

            var behind = pending.Count > 0
                ? $"its migrations {string.Join(", ", pending)} are not applied"
                : $"the data steps of {string.Join(", ", steps)} have not run";
            throw new InvalidOperationException(
                $"The database is behind {typeof(TContext).Name}: {behind}, so the app did not start. Apply them with "
                + "`rask db migrate` (`dotnet App.dll rask db migrate` in the published app) — `rask deploy` runs it as a step "
                + "of its own before the new version starts. To have the app apply them as it starts instead, as it does in "
                + $"Development, set {RaskDatabase.MigrateOnStartKey} to true.");
        }
    }

    public async Task<IReadOnlyList<PendingMigration>> PendingAsync(CancellationToken cancellationToken)
    {
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            if (!db.Database.IsRelational())
            {
                return [];
            }

            var migrations = db.GetService<IMigrationsAssembly>();
            var provider = db.Database.ProviderName ?? "";
            var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).ToList();

            // An applied migration whose data steps have not run is pending too: the deploy's migrate step runs them,
            // since the new version's start only checks. Never exclusive — its schema is already there.
            var steps = pending.Count == 0 ? await DataSteps.PendingAsync(db, cancellationToken).ConfigureAwait(false) : [];
            return
            [
                .. pending.Select(id => new PendingMigration(
                    id,
                    migrations.Migrations.TryGetValue(id, out var type) &&
                    ExclusiveMigrations.IsExclusive(migrations.CreateMigration(type, provider)))),
                .. steps.Select(static id => new PendingMigration(id, Exclusive: false)),
            ];
        }
    }

    /// <summary>
    /// Whether <paramref name="db"/> has migrations to apply or check against — and its model none they miss. A model
    /// changed since its last migration stops the start (and <c>rask db migrate</c>) either way.
    /// </summary>
    private bool HasMigrations(TContext db)
    {
        if (!db.Database.IsRelational())
        {
            return false;
        }

        var context = typeof(TContext).Name;

        // A warning, not a failure: an app whose schema comes from somewhere else (EnsureCreated in a prototype, a test
        // host) still starts. And never EnsureCreated here — a schema no migration made cannot be evolved by the first
        // one that comes along.
        if (!db.Database.GetMigrations().Any())
        {
            MigrateOnStartLog.NoMigrations(_log, context);
            return false;
        }

        // What EF 9+ would throw from Migrate as PendingModelChangesWarning, said with the fix. Never suppressed: a model
        // change that silently never reaches the database is the bug this exists to prevent.
        if (db.Database.HasPendingModelChanges())
        {
            throw new InvalidOperationException(
                $"The {context} model has changed since its last migration, so the database cannot be brought up "
                + "to date. Add a migration for the change with `rask db add <Name>`, then apply it with "
                + "`rask db migrate` (in Development the app applies it as it starts).");
        }

        return true;
    }

    private async Task RunDataStepsAsync(TContext db, CancellationToken cancellationToken)
    {
        try
        {
            foreach (var migration in await DataSteps.RunPendingAsync(db, cancellationToken).ConfigureAwait(false))
            {
                MigrateOnStartLog.RanDataSteps(_log, migration);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            throw new InvalidOperationException(
                $"A data step of a migration failed: {e.Message} The schema is migrated; the step runs again on the next "
                + "`rask db migrate` (or start, where the app migrates as it starts), so fix its cause and run it again.",
                e);
        }
    }

    private static async Task ApplyAsync(TContext db, string names, CancellationToken cancellationToken)
    {
        try
        {
            var session = await MigrationSession.Open(db, cancellationToken).ConfigureAwait(false);
            await using (session.ConfigureAwait(false))
            {
                await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            throw new InvalidOperationException(
                $"Applying {names} to the database failed: {e.Message} Each migration is its own transaction, so the "
                + "database holds the ones before it. Fix the cause and migrate again.",
                e);
        }
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>What a <c>RaskApp</c>'s code said about migrating on start (<c>c.MigrateOnStart</c>), which wins over the setting.</summary>
/// <param name="Migrate">Whether the start applies the migrations rather than only checking them.</param>
internal sealed record MigrateOnStartChoice(bool Migrate);
